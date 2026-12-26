using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Xml.Linq;

namespace BobDIL
{
    public sealed class SavedVehicle
    {
        public string label,model,directory,digest;
        public FmuVehicleLayout layout;
        public string Description
        {
            get
            {
                string kind=layout==FmuVehicleLayout.FullMBD ? "Full MBD · offline speeds possible" :
                    layout==FmuVehicleLayout.LiteDIL ? "Lite" : "Compact";
                return kind+"   /   "+digest.Substring(0,10)+"   /   "+model;
            }
        }
    }

    // Copy and inspect outside the simulation thread. No FMU code runs at import.
    public static class VehicleLibrary
    {
        public static string Root
        {
            get
            {
                string data=Environment.GetEnvironmentVariable("XDG_DATA_HOME");
                if(string.IsNullOrEmpty(data) || !Path.IsPathRooted(data))
                    data=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Personal),".local","share");
                return Path.Combine(data,"BobDyn","BobDIL","Vehicles");
            }
        }
        static string Clean(string value)
        {
            var text=new string(value.Where(c=>!char.IsControl(c) && c!='<' && c!='>').Take(64).ToArray());
            return text.Trim();
        }
        static SavedVehicle Inspect(string directory,string digest)
        {
            var xml=FmuSession.ReadDescription(directory);
            var variables=xml.Element("ModelVariables").Elements("ScalarVariable")
                .ToDictionary(v=>(string)v.Attribute("name"),StringComparer.Ordinal);
            bool Real(string key) => variables.TryGetValue(key,out var v) && v.Element("Real")!=null &&
                uint.TryParse((string)v.Attribute("valueReference"),out _);
            foreach(string name in CompactFmuModel.Commands)
                if(!Real(name) || (string)variables[name].Attribute("causality")!="input")
                    throw new InvalidDataException("Driver FMU required. Missing input "+name+".");
            if(!Real("initialVel") || (string)variables["initialVel"].Attribute("causality")!="parameter" ||
               !CompactFmuModel.Reference.All(Real))
                throw new InvalidDataException("The vehicle must expose initialVel and its chassis reference position.");
            foreach(FmuVehicleLayout layout in Enum.GetValues(typeof(FmuVehicleLayout)))
                if(CompactFmuModel.Channels(layout).All(Real))
                    return new SavedVehicle {directory=directory,digest=digest,layout=layout,
                        label=Clean(File.ReadAllText(Path.Combine(directory,"label.txt"))),
                        model=Clean((string)xml.Attribute("modelName"))};
            throw new InvalidDataException("Unsupported vehicle channels. Export a BobLib driver FMU with chassis pose and wheel states.");
        }

        public static List<SavedVehicle> Load(string root,Action<string> warn)
        {
            var result=new List<SavedVehicle>();
            if(!Directory.Exists(root)) return result;
            foreach(string dir in Directory.GetDirectories(root).OrderByDescending(Directory.GetLastWriteTimeUtc))
            {
                string id=Path.GetFileName(dir);
                if(id.Length!=64 || !id.All(Uri.IsHexDigit)) continue;
                try { result.Add(Inspect(dir,id)); }
                catch(Exception e) { warn("Unavailable FMU "+id.Substring(0,10)+". "+e.Message); }
            }
            return result;
        }

        static void Extract(ZipArchive zip,string stage)
        {
            const long limit=1024L*1024*1024;
            long total=0;
            byte[] buffer=new byte[81920];
            if(zip.Entries.Count>50000) throw new InvalidDataException("Too many archive entries.");
            foreach(var entry in zip.Entries)
            {
                string path=entry.FullName.Replace('\\','/');
                if(path.StartsWith("/",StringComparison.Ordinal) || path.Split('/').Any(part=>part==".." || part==".") ||
                   ((entry.ExternalAttributes>>16)&0xf000)==0xa000)
                    throw new InvalidDataException("Invalid archive path or symbolic link.");
                if(path!="modelDescription.xml" && !path.StartsWith("resources/",StringComparison.Ordinal) &&
                   !path.StartsWith("binaries/linux64/",StringComparison.Ordinal)) continue;
                if(path.EndsWith("/",StringComparison.Ordinal)) continue;
                string target=Path.GetFullPath(Path.Combine(stage,path));
                if(!target.StartsWith(stage+Path.DirectorySeparatorChar,StringComparison.Ordinal))
                    throw new InvalidDataException("Invalid archive path.");
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                using(var input=entry.Open())
                using(var output=new FileStream(target,FileMode.CreateNew,FileAccess.Write))
                {
                    int read;
                    while((read=input.Read(buffer,0,buffer.Length))>0)
                    {
                        total+=read;
                        if(total>limit) throw new InvalidDataException("Extracted FMU exceeds 1 GiB.");
                        output.Write(buffer,0,read);
                    }
                    if(output.Length!=entry.Length) throw new InvalidDataException("Incomplete archive entry.");
                }
            }
            Directory.CreateDirectory(Path.Combine(stage,"resources"));
        }
        public static SavedVehicle Import(string root,string source,string label)
        {
            if(!string.Equals(Path.GetExtension(source),".fmu",StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Choose a BobSim .fmu file.");
            string stage=Path.Combine(Path.GetFullPath(root),".import-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stage);
            try
            {
                string archive=Path.Combine(stage,"vehicle.fmu");
                string id;
                using(var file=File.OpenRead(source))
                {
                    if(file.Length>1024L*1024*1024) throw new InvalidDataException("FMU exceeds 1 GiB.");
                    using(var copy=File.Create(archive)) file.CopyTo(copy);
                }
                using(var file=File.OpenRead(archive))
                using(var hash=SHA256.Create())
                    id=BitConverter.ToString(hash.ComputeHash(file)).Replace("-","").ToLowerInvariant();
                string destination=Path.Combine(Path.GetFullPath(root),id);
                if(Directory.Exists(destination)) return Inspect(destination,id);
                using(var file=File.OpenRead(archive))
                using(var zip=new ZipArchive(file,ZipArchiveMode.Read)) Extract(zip,stage);
                label=Clean(label??"");
                if(label.Length==0) label=Clean(Path.GetFileNameWithoutExtension(source));
                if(label.Length==0) label="Vehicle";
                File.WriteAllText(Path.Combine(stage,"label.txt"),label);
                var saved=Inspect(stage,id);
                Directory.Move(stage,destination);
                saved.directory=destination;
                return saved;
            }
            finally { if(Directory.Exists(stage)) Directory.Delete(stage,true); }
        }
    }
}
