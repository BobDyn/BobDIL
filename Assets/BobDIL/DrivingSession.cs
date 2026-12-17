using System;
using UnityEngine;

namespace BobDIL
{
    public enum DrivingMenuPage { Home, Drive, Garage, Design }
    public sealed partial class DrivingSession : MonoBehaviour
    {
        public Transform vehicle;
        public VehicleVisuals visuals;
        public PracticeTrack track;
        public DrivingCamera view;
        public DrivingModelProvider modelProvider;
        public string ModelName => modelProvider!=null ? modelProvider.DisplayName : "No vehicle model";
        public KeyboardDriver Keyboard { get; private set; }
        public DriverSettings Settings => Keyboard.Settings;
        public DriverCommand Inputs { get; private set; }
        public DrivingState State => worker!=null || model==null ? authoritative : model.State;
        public bool MainMenu { get; private set; } = true;
        public DrivingMenuPage MenuPage { get; private set; } = DrivingMenuPage.Home;
        public DrivingMenuCatalog Catalog { get; private set; }
        public bool ModelReady => modelReady;
        public bool HasActiveModel => model!=null;
        public bool Initializing { get; private set; }
        public double PredictionSeconds => worker!=null && !Paused ? presentation.PredictionSeconds : 0;
        public bool PredictionHolding => worker!=null && !Paused && presentation.Holding;
        public bool Reconciling => worker!=null && !Paused && presentation.Reconciling;
        public PracticeLaps Laps { get; private set; } = new PracticeLaps();
        public bool Paused { get; private set; } = true;
        public bool Ready { get; private set; } = true;
        public bool SettingsOpen { get; set; }
        public DriverAction? Binding { get; set; }
        public bool OffTrack { get; private set; }
        public bool WrongWay { get; private set; }
        public DriveSelection SelectedDirection { get; private set; } = DriveSelection.Drive;
        public double Elapsed { get; private set; }
        public double DroppedTime => clock.Dropped;
        public string Message { get; private set; }
        public string RecordingPath => telemetry.Path;
        public bool Recording => telemetry.Recording;
        public bool Initialized => Keyboard!=null;
        public const double Tick=DrivingClock.Step;
        IDrivingModel model;
        DrivingWorker worker;
        bool pacedLite;
        DrivingState authoritative;
        readonly DrivingPresentation presentation=new DrivingPresentation();
        double presentationTime,completedTime;
        bool modelReady;
        IDriverInput driver;
        DrivingState previous;
        readonly DrivingTelemetry telemetry=new DrivingTelemetry();
        DrivingClock clock=new DrivingClock();
        Action tickInput;
        float rootHeight,halfWidth,wheelbase,messageUntil;
        bool startWhenReady;
        bool recoveringStep;
        double nextRecoveryTime;
        PracticeAudio sound;
        CockpitWheel cockpit;
        int previousFrameRate,previousVSync;
        bool ownsFrameBudget;

        void Awake()
        {
            if(vehicle==null || visuals==null || track==null || view==null)
            { Debug.LogError("Open BobDIL → Open Driving Practice: driving references are missing."); enabled=false; return; }
            previousFrameRate=Application.targetFrameRate; previousVSync=QualitySettings.vSyncCount;
            ownsFrameBudget=true;
            QualitySettings.vSyncCount=0;
            Application.targetFrameRate=30;
            gameObject.AddComponent<DrivingLighting>();
            if(view.GetComponent<PresentationCamera>()==null) view.gameObject.AddComponent<PresentationCamera>();
            Keyboard=new KeyboardDriver();
            Catalog=Resources.Load<DrivingMenuCatalog>("DrivingMenuCatalog");
            driver=Keyboard;
            LoadGarage();
            LoadSteering();
            var args=Environment.GetCommandLineArgs();
            int import=Array.IndexOf(args,"-importFmu"), label=Array.IndexOf(args,"-vehicleName");
            if(import>=0 && import+1<args.Length)
            {
                MenuPage=DrivingMenuPage.Garage;
                ImportVehicle(args[import+1],label>=0 && label+1<args.Length?args[label+1]:null);
            }
            if(visuals.Vehicle==null) visuals.Rebuild();
            try
            {
                var savedFrame=FrameDesignStore.Load(FrameDesignStore.DirectoryFor(visuals.vehicleConfig),visuals.Vehicle);
                if(savedFrame!=null) visuals.UseFrame(savedFrame);
            }
            catch(Exception error) { Notify("Saved frame could not load: "+error.Message); }
            var points=visuals.Vehicle.Hardpoints();
            float front=points["front.left.suspension.wheel_center_m"].z;
            float rear=points["rear.left.suspension.wheel_center_m"].z;
            wheelbase=Mathf.Abs(front-rear);
            float minimum=0;
            foreach(var wheel in visuals.Vehicle.wheels)
            {
                minimum=Mathf.Min(minimum,points[wheel.center].y-wheel.radius_m);
                halfWidth=Mathf.Max(halfWidth,Mathf.Abs(points[wheel.center].x)+wheel.SectionWidth*.5f);
            }
            visuals.SetOrigin(ConfigGeometry.Point(visuals.Vehicle.preview_origin_m));
            rootHeight=visuals.Origin.y-minimum+.028f;
            tickInput=() => {
                Inputs=driver.Read((float)Tick);
                if(worker==null) Advance(Inputs);
                else
                {
                    var command=Inputs; command.direction=SelectedDirection; Inputs=command;
                    if(!pacedLite && !worker.Submit(command)) throw new InvalidOperationException("FMU fell behind the bounded input queue.");
                }
            };
            view.target=vehicle;
            view.SetMode((DrivingView)Mathf.Clamp(Settings.cameraMode,0,2));
            var orbit=view.GetComponent<VehicleOrbitCamera>(); if(orbit!=null) orbit.enabled=false;
            sound=gameObject.AddComponent<PracticeAudio>();
            cockpit=vehicle.gameObject.AddComponent<CockpitWheel>(); cockpit.Build(visuals.surfaceShader);
            ApplySettings(); PreviewGrid();
        }
        void Start()
        {
            var args=Environment.GetCommandLineArgs();
            int replay=Array.IndexOf(args,"-recordedLap");
            if(replay>=0)
            {
                try { if(replay+1>=args.Length) throw new ArgumentException("Missing recording file."); OpenLap(args[replay+1],Array.IndexOf(args,"-verifyLap")>=0); }
                catch(Exception e) { Debug.LogException(e); Application.Quit(1); }
                return;
            }
            if(Array.IndexOf(args,"-michiganPractice")<0) return;
            // An explicit practice launch should never substitute another course or an old vehicle on import failure.
            if(Array.IndexOf(args,"-importFmu")>=0)
            {
                practiceAfterImport=Importing;
                return;
            }
            StartMichiganPractice();
        }
        bool practiceAfterImport;
        void StartMichiganPractice()
        {
            NavigateMenu(DrivingMenuPage.Drive);
            var course=Catalog==null ? null : Array.Find(Catalog.courses,c=>c!=null && c.name=="michigan-2019-sae");
            if(course!=null) SelectCourse(course);
            if(course==null || track.coneMap!=course || track.Config?.IndependentMarkers!=true)
            {
                Notify("Michigan 2019 SAE plan unavailable.");
                return;
            }
            StartPractice();
        }
        void PreviewGrid()
        {
            authoritative=new DrivingState {position=track.GridPosition+Vector3.up*rootHeight,rotation=track.GridRotation,direction=DriveSelection.Drive};
            ApplyDisplay(authoritative);
            visuals.SetDrivingPose(0,0); cockpit.Set(0);
            view.menuPreview=true; view.lookBack=false; view.Snap(); view.Apply(0);
        }
        public void SelectCourse(TextAsset map)
        {
            if(!MainMenu || track.coneMap==map) return;
            try { if(map!=null) TrackConfig.Read(map.text); }
            catch(Exception error) { Notify("Course unavailable: "+error.Message); return; }
            track.coneMap=map; track.Build(); PreviewGrid();
        }
        public void StartPractice()
        {
            if(!MainMenu || Binding.HasValue) return;
            if(Importing) { Notify("Waiting for the vehicle to finish importing."); return; }
            if(modelProvider==null) { Notify("Choose a vehicle model first."); return; }
            try
            {
                model=modelProvider.Create(new DrivingModelSetup {wheelbase=wheelbase,vehicleConfig=visuals.vehicleConfig,visualOrigin=visuals.Origin,stepSeconds=Tick});
                if(model==null) throw new InvalidOperationException("Vehicle model is unavailable.");
                if(modelProvider.UseWorkerThread) worker=new DrivingWorker(model);
                pacedLite=worker!=null && modelProvider is CompactFmuModelProvider compact &&
                    compact.layout==FmuVehicleLayout.LiteDIL;
                MainMenu=false; SettingsOpen=false; view.menuPreview=false;
                Debug.Log($"Practice starting on {track.TrackName} with {ModelName} at {track.GridPosition}");
                Laps=new PracticeLaps(); Elapsed=0; clock=new DrivingClock();
                nextRecoveryTime=0;
                ResetCar();
                if(modelReady) Resume();
                else startWhenReady=Initializing;
            }
            catch(Exception error)
            { ReturnToMenu(); Notify("Could not start practice: "+error.Message); Debug.LogException(error); }
        }
        public void ReturnToMenu()
        {
            startWhenReady=false; Pause();
            try { telemetry.Dispose(); } catch(Exception error) { Debug.LogWarning(error.Message); }
            ReleaseModel(); modelReady=false; Initializing=false; MainMenu=true; Ready=true;
            SettingsOpen=false; Binding=null; Inputs=default; Message=null;
            MenuPage=DrivingMenuPage.Home;
            PreviewGrid();
        }
        public void NavigateMenu(DrivingMenuPage page)
        {
            if(!MainMenu) return;
            if(SettingsOpen) CloseSettings();
            Binding=null; MenuPage=page; driver.Clear();
        }
        public void CloseSettings()
        {
            Binding=null; SettingsOpen=false; ApplySettings(); Keyboard.Save(); driver.Clear();
        }
        public void ApplySettings()
        {
            view.fov=Settings.cameraFov; view.seatHeight=Settings.seatHeight; view.seatForward=Settings.seatForward;
        }
        void Update()
        {
            if(Replaying) { UpdateLap();return; }
            if(Keyboard==null) return;
            // Presentation cadence is separate from the fixed-step driving clock.
            // Enter driving cadence while the worker initializes. The first
            // physics interval then starts after the menu frame cap has lifted.
            bool preparingDrive=pacedLite && Initializing && startWhenReady;
            Application.targetFrameRate=!Application.isFocused?15:MainMenu || (Paused && !preparingDrive)?30:60;
            Keyboard.UpdateButtons();
            if(!string.IsNullOrEmpty(Message) && Time.unscaledTime>messageUntil) Message=null;
            CheckImport();
            if(Binding.HasValue) { driver.Clear(); return; }
            if(MainMenu)
            {
                // Design owns text entry, orbiting and Escape-to-cancel.
                if(MenuPage==DrivingMenuPage.Design && !SettingsOpen) return;
                if(Input.GetKeyDown(KeyCode.Escape))
                { if(SettingsOpen) CloseSettings(); else NavigateMenu(DrivingMenuPage.Home); }
                if(Keyboard.Down(DriverAction.Settings)) { if(SettingsOpen) CloseSettings(); else SettingsOpen=true; }
                if(Input.GetKeyDown(KeyCode.Return) && !SettingsOpen)
                {
                    if(MenuPage==DrivingMenuPage.Home) NavigateMenu(DrivingMenuPage.Drive);
                    else if(MenuPage==DrivingMenuPage.Drive) StartPractice();
                }
                return;
            }
            if(model==null) return;
            bool wasPaused=Paused;
            DrainWorker();
            if(Keyboard.Down(DriverAction.Pause) || Input.GetKeyDown(KeyCode.Escape))
            { if(SettingsOpen) CloseSettings(); else if(Paused) Resume(); else Pause(); }
            if(Keyboard.Down(DriverAction.Settings))
            { if(SettingsOpen) CloseSettings(); else { SettingsOpen=true; Pause(); } }
            if(Input.GetKeyDown(KeyCode.Return) && Paused && !SettingsOpen) Resume();
            if(Keyboard.Down(DriverAction.Camera)) { view.Cycle(); Settings.cameraMode=(int)view.mode; }
            if(Keyboard.Down(DriverAction.Cockpit)) { view.SetMode(DrivingView.Cockpit); Settings.cameraMode=0; }
            if(Keyboard.Down(DriverAction.Reset)) { startWhenReady=false; ResetCar(); }
            if(Keyboard.Down(DriverAction.Record)) ToggleRecording();
            view.lookBack=!Paused && Keyboard.Held(DriverAction.LookBack);
            if(!Paused)
            {
                if(Keyboard.Down(DriverAction.Reverse))
                {
                    if(!modelProvider.SupportsReverse) Notify("This FMU has no reverse input. Use R to reset.");
                    else if(Mathf.Abs(State.speed)>.5f) Notify("Stop before selecting reverse / drive.");
                    else SelectedDirection=SelectedDirection==DriveSelection.Reverse ? DriveSelection.Drive : DriveSelection.Reverse;
                }
                if(Keyboard.Down(DriverAction.Neutral))
                {
                    if(SelectedDirection!=DriveSelection.Neutral) SelectedDirection=DriveSelection.Neutral;
                    else if(State.speed>=-.5f) SelectedDirection=DriveSelection.Drive;
                    else Notify("Stop before selecting drive.");
                }
                // The previous interval belongs to initialization or pause when
                // the worker becomes ready during this Update.
                double frame=wasPaused ? 0 : Time.unscaledDeltaTime;
                // Catch up all normal frame time at 120 Hz. Only long application
                // stalls are discarded, explicitly tracked, and invalidate this lap.
                if(frame>.25) Laps.Invalidate("Application stalled");
                float alpha;
                try
                {
                    alpha=clock.Advance(frame,tickInput);
                    if(pacedLite)
                    {
                        var command=Inputs; command.direction=SelectedDirection;
                        presentationTime=worker.Publish(command);
                    }
                }
                catch(Exception error)
                {
                    Pause(); modelReady=false; Laps.Invalidate("Vehicle model error");
                    Notify("Vehicle model stopped. Reset with R: "+error.Message); Debug.LogException(error); return;
                }
                if(worker!=null)
                {
                    if(!pacedLite) presentationTime+=Math.Min(frame,.25);
                    DrainWorker();
                    if(!Paused)
                    {
                        var display=presentation.Sample(presentationTime-Tick,(float)frame);
                        ApplyDisplay(display);
                        if(presentationTime-completedTime>.25)
                        {
                            Pause(); Laps.Invalidate("FMU could not keep up");
                            Notify("FMU more than 250 ms behind. Paused; press Enter to resume.");
                        }
                    }
                }
                else ApplyDisplay(DrivingPresentation.Blend(previous,State,alpha));
            }
            sound.Set(State,Inputs,!Paused,Settings.volume);
        }
        bool barrierContact;
        void Advance(DriverCommand command)
        {
            command.direction=SelectedDirection; Inputs=command;
            var sample=track.SampleAt(State.position);
            bool grass=false;
            previous=State;
            model.Step(command,(float)Tick,grass?.5f:1,grass?2.5f:0);
            sample=track.SampleAt(State.position);
            RecordCompleted(command,sample);
        }
        void RecordCompleted(DriverCommand command,PracticeTrack.Sample sample)
        {
            Vector3 forward=State.rotation*Vector3.forward,right=State.rotation*Vector3.right;
            Vector3 extents=new Vector3(Mathf.Abs(right.x)*halfWidth+Mathf.Abs(forward.x)*(wheelbase*.6f+.25f),0,
                Mathf.Abs(right.z)*halfWidth+Mathf.Abs(forward.z)*(wheelbase*.6f+.25f));
            bool contact=track.Lot!=null && track.Lot.TryContact(State.position,extents,out _);
            if(contact && track.Lot.TryContact(State.position,extents,out var hit))
            {
                if(!barrierContact)track.Lot.Impact(hit.point,hit.normal,Mathf.Abs(State.speed));
                if(modelProvider.SupportsBarriers)
                {
                    model.Constrain(hit.position,hit.normal);sample=track.SampleAt(State.position);
                }
                else if(!barrierContact)Notify("Barrier contact · FMU contact forces unavailable");
                Laps.Invalidate("Barrier contact");
            }
            barrierContact=contact;
            OffTrack=sample.Outside(halfWidth);
            WrongWay=Mathf.Abs(State.speed)>1 && Vector3.Dot(State.rotation*Vector3.forward*Mathf.Sign(State.speed),sample.tangent)<-.3f;
            Elapsed+=Tick; Laps.Step(sample.progress,Tick,OffTrack);
            try { telemetry.Sample(Elapsed,command,State,sample.lateral,Laps); }
            catch(Exception error) { telemetry.Dispose(); Notify("Recording stopped: "+error.Message); }
        }
        void DrainWorker()
        {
            if(worker==null) return;
            while(worker.TryRead(out var result))
            {
                if(result.error!=null)
                {
                    // Lite already retried recoverable integration errors in the FMU.
                    // A failed DoStep leaves the native instance unusable. Start a
                    // fresh attempt only once until a second of driving succeeds.
                    if(pacedLite && !result.reset && !Paused && !SettingsOpen &&
                       result.error is FmuStepException && Elapsed>=nextRecoveryTime)
                    {
                        Debug.LogWarning($"Lite step failed at {Elapsed:F3} s. Restarting at grid. {result.error.Message}");
                        Laps.Invalidate("Vehicle model error");
                        nextRecoveryTime=Elapsed+1;
                        ResetCar();
                        recoveringStep=true;
                        startWhenReady=true;
                        return;
                    }
                    recoveringStep=false;
                    Pause(); modelReady=false; Initializing=false; Laps.Invalidate("Vehicle model error");
                    Notify("Vehicle model stopped. Reset with R: "+result.error.Message); Debug.LogException(result.error); return;
                }
                previous=State; authoritative=result.state; completedTime=result.time;
                if(result.reset)
                {
                    modelReady=true; Initializing=false; presentationTime=0; previous=State;
                    presentation.Reset(State); ApplyDisplay(State); view.Snap(); view.Apply(0);
                    if(!startWhenReady) Notify("Car reset to start. Press Enter to drive.");
                    else if(recoveringStep) Notify("FMU restarted at grid. Previous lap discarded. Reapply controls.");
                    else Message=null;
                    recoveringStep=false;
                    if(startWhenReady) { startWhenReady=false; Resume(); }
                }
                else
                {
                    presentation.Add(State,result.time);
                    RecordCompleted(result.command,track.SampleAt(State.position));
                    if(Paused) { presentationTime=completedTime; ApplyDisplay(State); }
                }
            }
        }
        void ApplyDisplay(DrivingState display)
        {
            display=track.DisplayState(display);
            vehicle.SetPositionAndRotation(display.position,display.rotation);
            if(display.hasWheelStates) { visuals.SetWheelPose(display.wheelAngles,display.wheelSteer); cockpit.SetAngle(display.handwheelAngle); }
            else { visuals.SetDrivingPose(display.distance,display.steeringAngle); cockpit.Set(Inputs.steering); }
        }
        void ApplyWheelPose(float alpha)
        {
            if(State.hasWheelStates)
                visuals.SetWheelPose(Vector4.Lerp(previous.wheelAngles,State.wheelAngles,alpha),Vector4.Lerp(previous.wheelSteer,State.wheelSteer,alpha));
            else visuals.SetDrivingPose(Mathf.Lerp(previous.distance,State.distance,alpha),Mathf.Lerp(previous.steeringAngle,State.steeringAngle,alpha));
        }
        public void Resume()
        {
            if(MainMenu || model==null || !modelReady || Binding.HasValue) return;
            DrainWorker();
            if(!modelReady) return;
            presentationTime=completedTime; presentation.Reset(State,completedTime);
            SettingsOpen=false; Paused=false; Ready=false; driver.Clear(); clock.ResetInterpolation(); view.Snap();
            if(driver==Keyboard && State.hasWheelStates) Keyboard.ResumeSteering(State.handwheelAngle);
        }
        public void Pause()
        {
            startWhenReady=false;
            Paused=true; driver?.Clear(); Inputs=default; clock.ResetInterpolation();
            if(modelReady) worker?.Pause();
            if(model!=null)
            { previous=State; ApplyDisplay(State); ApplyWheelPose(1); }
            if(sound!=null && model!=null) sound.Set(State,Inputs,false,0);
            try { telemetry.Flush(); } catch(Exception error) { telemetry.Dispose(); Notify(error.Message); }
            Keyboard?.Save();
        }
        public void ResetCar()
        {
            recoveringStep=false;
            barrierContact=false;
            if(model==null) return;
            startWhenReady=false;
            Paused=true; Ready=true; modelReady=false; driver.Clear(); Inputs=default; clock.ResetInterpolation();
            if(sound!=null) sound.Set(State,Inputs,false,0);
            if(worker!=null)
            {
                Initializing=true;
                worker.Reset(track.GridPosition+Vector3.up*rootHeight,track.GridRotation);
                SelectedDirection=DriveSelection.Drive; Laps.ResetAttempt(); OffTrack=WrongWay=false;
                completedTime=presentationTime=0;
                Notify("Initializing FMU…"); return;
            }
            try { model.Reset(track.GridPosition+Vector3.up*rootHeight,track.GridRotation); }
            catch(Exception error) { Notify("Vehicle reset failed: "+error.Message); Debug.LogException(error); return; }
            modelReady=true;
            previous=State; SelectedDirection=DriveSelection.Drive; clock.ResetInterpolation(); Inputs=default; driver.Clear();
            Laps.ResetAttempt(); OffTrack=WrongWay=false;
            ApplyDisplay(State); ApplyWheelPose(1); cockpit.Set(0);
            view.Snap(); view.Apply(0); Notify("Car reset to start. Press Enter to drive.");
        }
        public void ToggleRecording()
        {
            if(MainMenu) return;
            try
            {
                if(telemetry.Recording) { telemetry.Dispose(); Notify("Saved telemetry: "+telemetry.Path); }
                else { telemetry.Start(); Notify("Recording driver inputs and vehicle telemetry."); }
            }
            catch(Exception error) { telemetry.Dispose(); Notify("Recording unavailable: "+error.Message); }
        }
        public void Notify(string message) { Message=message; messageUntil=Time.unscaledTime+7; }
        void OnApplicationFocus(bool focused) { if(!focused && Keyboard!=null && !Replaying) { if(!MainMenu) Pause(); else Keyboard.Save(); } }
        void ReleaseModel()
        {
            if(worker!=null) { worker.Dispose(); worker=null; }
            else model?.Dispose();
            model=null;
        }
        void OnDisable()
        {
            if(ownsFrameBudget)
            {
                Application.targetFrameRate=previousFrameRate; QualitySettings.vSyncCount=previousVSync;
                ownsFrameBudget=false;
            }
            Keyboard?.Save();
            try { telemetry.Dispose(); } catch(Exception error) { Debug.LogWarning(error.Message); }
            ReleaseModel();
        }
    }
}
