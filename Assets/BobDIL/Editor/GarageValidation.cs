using System;
using System.IO;
using System.IO.Compression;
using System.Xml.Linq;
using UnityEditor;
using UnityEngine;

namespace BobDIL.Editor
{
    public static class GarageValidation
    {
        // Exercise the archive and layout checks without executing a model.
        [MenuItem("BobDIL/Validate Garage")]
        public static void Run()
        {
            var root=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"bobdil-"+Guid.NewGuid().ToString("N"))).FullName;
            string path=Path.Combine(root,"vehicle.fmu");
            string library=Path.Combine(root,"library");
            var description=XElement.Load(Path.Combine(Application.streamingAssetsPath,"LiteDIL","modelDescription.xml"));
            string id=(string)description.Element("CoSimulation").Attribute("modelIdentifier");
            void Pack(string resource)
            {
                using(var file=File.Create(path))
                using(var zip=new ZipArchive(file,ZipArchiveMode.Create))
                {
                    using(var xml=zip.CreateEntry("modelDescription.xml").Open()) description.Save(xml);
                    zip.CreateEntry("binaries/linux64/"+id+".so");
                    zip.CreateEntry(resource);
                }
            }
            void Reject()
            {
                try { VehicleLibrary.Import(library,path,"Invalid"); }
                catch(InvalidDataException) { return; }
                throw new Exception("Invalid archive was accepted.");
            }
            try
            {
                Pack("resources/first");
                var one=VehicleLibrary.Import(library,path,"One");
                if(one.layout!=FmuVehicleLayout.LiteDIL || VehicleLibrary.Import(library,path,"Duplicate").label!="One")
                    throw new Exception("Failed layout or duplicate detection.");
                Pack("resources/second");
                var two=VehicleLibrary.Import(library,path,"Two");
                if(one.digest==two.digest) throw new Exception("Revisions collided.");
                Pack("resources/../../escaped");
                Reject();
                foreach(var v in description.Element("ModelVariables").Elements("ScalarVariable"))
                    if((string)v.Attribute("name")=="brakePedalCommand") v.SetAttributeValue("causality","local");
                Pack("resources/third");
                Reject();
                File.Delete(path);
                var saved=VehicleLibrary.Load(library,msg=>{throw new Exception(msg);});
                if(saved.Count!=2 || Directory.GetDirectories(library).Length!=2 || File.Exists(Path.Combine(library,"escaped")))
                    throw new Exception("Garage persistence or staging cleanup failed.");
                Debug.Log("BobDIL Garage validation passed.");
            }
            finally { Directory.Delete(root,true); }
        }
    }
}
