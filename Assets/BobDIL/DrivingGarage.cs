using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;

namespace BobDIL
{
    public sealed partial class DrivingSession
    {
        const string SelectedModel="BobDIL.Garage.Vehicle";
        public readonly List<CompactFmuModelProvider> SavedModels=new List<CompactFmuModelProvider>();
        Task<SavedVehicle> importing;
        public bool Importing => importing!=null;

        CompactFmuModelProvider AddSavedModel(SavedVehicle entry)
        {
            var existing=SavedModels.Find(p=>p.saved.digest==entry.digest);
            if(existing!=null) return existing;
            var provider=ScriptableObject.CreateInstance<CompactFmuModelProvider>();
            provider.hideFlags=HideFlags.DontSave;
            provider.saved=entry;
            provider.layout=entry.layout;
            SavedModels.Add(provider);
            return provider;
        }
        static string SelectionKey(DrivingModelProvider provider)
        {
            if(provider is CompactFmuModelProvider compact && compact.saved!=null)
                return compact.saved.digest;
            return "asset/"+provider.name;
        }
        void LoadGarage()
        {
            string id=PlayerPrefs.GetString(SelectedModel,"");
            try
            {
                foreach(var entry in VehicleLibrary.Load(VehicleLibrary.Root,Notify)) AddSavedModel(entry);
            }
            catch(Exception e) { Notify("Could not open saved vehicles. "+e.Message); }
            foreach(var provider in SavedModels)
                if(SelectionKey(provider)==id) { modelProvider=provider; return; }
            if(Catalog!=null)
                foreach(var provider in Catalog.models)
                    if(provider!=null && SelectionKey(provider)==id) { modelProvider=provider; return; }
            if(id.Length>0) { modelProvider=null; Notify("Saved vehicle unavailable. Choose a vehicle in the Garage."); }
        }
        string SteeringKey => "BobDIL.HandwheelRadians."+SelectionKey(modelProvider);
        void LoadSteering()
        {
            if(!(modelProvider is CompactFmuModelProvider fmu))
            {
                Keyboard.ConfigureSteering(0,0);
                return;
            }
            float reference=fmu.maximumHandwheelRadians;
            float initial=fmu.saved!=null && fmu.layout==FmuVehicleLayout.LiteDIL ? 90*Mathf.Deg2Rad : reference;
            float limit=PlayerPrefs.GetFloat(SteeringKey,initial);
            Keyboard.ConfigureSteering(reference,limit>0 && limit<=120*Mathf.Deg2Rad ? limit : initial);
        }
        public void SetHandwheelLimit(float radians)
        {
            if(!(modelProvider is CompactFmuModelProvider) || (!MainMenu && !Paused)) return;
            if(radians==0) PlayerPrefs.DeleteKey(SteeringKey);
            else if(radians>0 && radians<=120*Mathf.Deg2Rad) PlayerPrefs.SetFloat(SteeringKey,radians);
            else return;
            PlayerPrefs.Save();
            LoadSteering();
        }
        public void SelectVehicle(DrivingModelProvider provider)
        {
            if(!MainMenu || provider==null) return;
            modelProvider=provider;
            LoadSteering();
            PlayerPrefs.SetString(SelectedModel,SelectionKey(provider));
            PlayerPrefs.Save();
        }
        public void ImportVehicle(string path,string label)
        {
            if(!MainMenu || Importing) return;
            importing=Task.Run(()=>VehicleLibrary.Import(VehicleLibrary.Root,path,label));
        }
        void CheckImport()
        {
            if(importing==null || !importing.IsCompleted) return;
            bool launch=practiceAfterImport && MenuPage==DrivingMenuPage.Garage && !SettingsOpen;
            practiceAfterImport=false;
            var task=importing;
            importing=null;
            try
            {
                var saved=AddSavedModel(task.GetAwaiter().GetResult());
                SelectVehicle(saved);
                if(launch) StartMichiganPractice();
                else Notify(saved.DisplayName+" selected in Garage.");
            }
            catch(Exception e) { Notify("Import failed. "+e.Message); }
        }
        void OnDestroy()
        {
            foreach(var provider in SavedModels) if(provider!=null) Destroy(provider);
        }
    }

    public sealed partial class DrivingHud
    {
        bool importingVehicle;
        string archivePath="",archiveName="";
        Task<string> picker;

        static string ChooseArchive()
        {
            var options=new System.Diagnostics.ProcessStartInfo {
                FileName="zenity",Arguments="--file-selection --title=\"Choose a BobSim FMU\" --file-filter=\"FMU files | *.fmu *.FMU\"",
                UseShellExecute=false,RedirectStandardOutput=true,CreateNoWindow=true
            };
            using(var process=System.Diagnostics.Process.Start(options))
            {
                string path=process.StandardOutput.ReadToEnd().TrimEnd('\n','\r');
                process.WaitForExit();
                return process.ExitCode==0?path:"";
            }
        }
        void GarageImport()
        {
            if(picker!=null && picker.IsCompleted)
            {
                try
                {
                    string path=picker.GetAwaiter().GetResult();
                    if(!string.IsNullOrEmpty(path)) archivePath=path;
                }
                catch(Exception) { session.Notify("File picker unavailable. Paste the full path to the FMU."); }
                picker=null;
            }
            if(!importingVehicle)
            {
                var area=GUILayoutUtility.GetRect(164,40,GUILayout.Width(164));
                if(MenuAction(area,session.Importing?"Importing…":"Import FMU",true) && !session.Importing)
                    importingVehicle=true;
                return;
            }
            GUILayout.Label("Only import trusted files. An FMU runs native code when practice starts.",menuSmall);
            GUILayout.Space(8);
            GUILayout.Label("BobSim FMU path",menuSmall);
            GUILayout.BeginHorizontal();
            archivePath=GUILayout.TextField(archivePath,GUILayout.Height(35),GUILayout.ExpandWidth(true));
            if(MenuAction(GUILayoutUtility.GetRect(104,35,GUILayout.Width(104)),picker==null?"Browse…":"Choosing…") && picker==null)
                picker=Task.Run(ChooseArchive);
            GUILayout.EndHorizontal();
            GUILayout.Space(6);
            GUILayout.Label("Vehicle name (optional)",menuSmall);
            archiveName=GUILayout.TextField(archiveName,48,GUILayout.Height(35));
            GUILayout.Space(10);
            GUILayout.BeginHorizontal();
            if(MenuAction(GUILayoutUtility.GetRect(160,38,GUILayout.Width(160)),"Save and select",true))
            {
                if(string.IsNullOrWhiteSpace(archivePath)) session.Notify("Choose an FMU or paste its path.");
                else if(picker==null)
                {
                    session.ImportVehicle(archivePath.Trim().Trim('"'),archiveName);
                    importingVehicle=false;
                }
            }
            GUILayout.Space(8);
            if(MenuAction(GUILayoutUtility.GetRect(100,38,GUILayout.Width(100)),"Cancel")) importingVehicle=false;
            GUILayout.EndHorizontal();
        }
    }
}
