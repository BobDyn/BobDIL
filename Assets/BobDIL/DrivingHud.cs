using System;
using UnityEngine;

namespace BobDIL
{
    public sealed partial class DrivingHud : MonoBehaviour
    {
        public DrivingSession session;
        readonly Color ink=new Color(.035f,.043f,.058f,.92f),accent=new Color(.31f,.63f,1),muted=new Color(.65f,.69f,.75f);
        GUIStyle text,small,title,speed,big,button;
        Texture2D map;
        Vector2 scroll;
        Vector2 mapMin,mapMax;
        Vector3[] mappedPoints;
        float scale;
        void Styles()
        {
            if(text!=null) return;
            text=new GUIStyle(GUI.skin.label) {font=Resources.Load<Font>("Menu/Inter"),fontSize=16}; text.normal.textColor=Color.white;
            small=new GUIStyle(text) {fontSize=12}; small.normal.textColor=muted;
            title=new GUIStyle(text) {fontSize=22,fontStyle=FontStyle.Bold};
            speed=new GUIStyle(text) {fontSize=56,fontStyle=FontStyle.Bold};
            big=new GUIStyle(text) {fontSize=32,fontStyle=FontStyle.Bold};
            button=new GUIStyle(GUI.skin.button) {fontSize=15,padding=new RectOffset(10,10,8,8)};
        }
        void OnGUI()
        {
            if(session==null || !session.Initialized) return;
            Styles();
            scale=Mathf.Clamp(Screen.height/900f,.75f,2.5f);
            var old=GUI.matrix; GUI.matrix=Matrix4x4.Scale(new Vector3(scale,scale,1));
            float width=Screen.width/scale,height=Screen.height/scale;
            if(session.MainMenu)
            {
                DrawMainMenu(width,height); GUI.matrix=old; return;
            }
            if(session.Replaying)
            {
                Panel(new Rect(18,18,278,84));
                Label(new Rect(30,26,254,30),"BOBDIL  /  LAP REPLAY",new GUIStyle(title){fontSize=18},accent);
                Label(new Rect(30,58,252,23),session.track.TrackName+"  ·  "+session.view.mode,small);
                Panel(new Rect(width/2-155,18,310,80));
                Label(new Rect(width/2-140,22,285,33),TimeText(session.Elapsed)+"  /  "+TimeText(session.ReplayDuration),title);
                Label(new Rect(width/2-140,56,284,22),session.Paused?"Paused    ·    Space to play":"Flying lap    ·    120 Hz recording",small);
                Meter(new Rect(width/2-140,82,280,4),(float)(session.Elapsed/session.ReplayDuration),accent);
                DrawMap(new Rect(width-218,18,200,190));DrawInstruments(width,height);DrawForceInstruments(width,height);
                Panel(new Rect(16,height-42,670,34));
                Label(new Rect(26,height-35,655,23),"Space   Play / pause     ← / →   Seek 5 s     C   Camera     1   Cockpit     R   Restart     Esc   Exit",small);
                GUI.matrix=old;return;
            }
            Panel(new Rect(18,18,260,78));
            Label(new Rect(32,26,235,28),"BOBDIL / PRACTICE",new GUIStyle(title){fontSize=18},accent);
            Label(new Rect(32,57,235,20),session.track.TrackName,small);
            Label(new Rect(32,77,235,18),"EV  ·  "+session.view.mode,small);
            DrawLaps(width);
            DrawMap(new Rect(width-218,18,200,190));
            DrawInstruments(width,height);
            DrawForceInstruments(width,height);
            Label(new Rect(20,height-28,width-40,22),$"Esc  Menu    ·    {Key(DriverAction.Camera)}  Camera    ·    {Key(DriverAction.Reset)}  Reset",small);
            if(session.Recording) Label(new Rect(32,110,250,22),"● RECORDING  ·  20 Hz",text,new Color(1,.3f,.25f));
            if(session.PredictionSeconds>.001 || session.Reconciling)
            {
                Panel(new Rect(18,139,300,52));
                Fill(new Rect(31,155,10,10),new Color(1,.12f,.10f));
                string status=session.PredictionHolding ? "FMU LATE · VISUAL HOLD" : session.PredictionSeconds>.001 ? "PREDICTING POSE" : "RE-ALIGNING";
                Label(new Rect(49,145,260,24),status,text,new Color(1,.3f,.25f));
                Label(new Rect(49,169,260,18),$"{session.PredictionSeconds*1000:F0} ms ahead · display only",small);
            }
            if(!session.Paused && (session.OffTrack || session.WrongWay))
            {
                Panel(new Rect(width/2-155,135,310,40));
                Label(new Rect(width/2-145,144,290,25),session.WrongWay?"WRONG WAY":"OFF TRACK — LAP INVALID",text,new Color(1,.65f,.2f));
            }
            if(!string.IsNullOrEmpty(session.Message) && !session.Paused)
            {
                Panel(new Rect(width/2-310,height-210,620,42));
                var wrap=new GUIStyle(small) {wordWrap=true};
                Label(new Rect(width/2-298,height-203,596,36),session.Message,wrap);
            }
            if(session.Paused) DrawMenu(width,height);
            GUI.matrix=old;
        }
        string Key(DriverAction action)
        {
            var key=session.Keyboard.Key(action);
            return key>=KeyCode.Alpha0 && key<=KeyCode.Alpha9 ? ((int)key-(int)KeyCode.Alpha0).ToString() : key.ToString();
        }
        void DrawLaps(float width)
        {
            if(width<850) return;
            Panel(new Rect(width/2-155,18,310,85));
            Label(new Rect(width/2-141,21,280,34),$"LAP {session.Laps.Completed+1}     {TimeText(session.Laps.Current)}",title);
            Label(new Rect(width/2-141,55,280,20),$"LAST  {TimeText(session.Laps.Last)}{(session.Laps.Last>0&&!session.Laps.LastValid?"  INVALID":"")}",small);
            Label(new Rect(width/2-141,76,280,20),$"BEST  {TimeText(session.Laps.Best)}",small,accent);
            if(!session.Laps.Valid) Label(new Rect(width/2-141,105,300,20),"Lap invalid: "+session.Laps.Reason,small,new Color(1,.65f,.2f));
        }
        public static string TimeText(double time) => time<=0?"--:--.---":$"{(int)(time/60):00}:{time%60:00.000}";
        void DrawInstruments(float width,float height)
        {
            float x=width/2-190,y=height-142;
            Panel(new Rect(x,y,380,96));
            Label(new Rect(x+16,y+1,155,65),Mathf.RoundToInt(Mathf.Abs(session.State.speed)*3.6f).ToString(),speed);
            Label(new Rect(x+19,y+65,130,20),"KM/H",small);
            string direction=session.State.direction==DriveSelection.Reverse?"R":session.State.direction==DriveSelection.Neutral?"N":"D";
            Label(new Rect(x+157,y+5,55,48),direction,big,accent);
            Label(new Rect(x+143,y+54,85,20),"EV",small);
            Meter(new Rect(x+237,y+18,122,9),session.Inputs.throttle,accent); Label(new Rect(x+237,y+29,122,18),"THROTTLE",small);
            Meter(new Rect(x+237,y+54,122,9),session.Inputs.brake,new Color(1,.32f,.22f)); Label(new Rect(x+237,y+65,122,18),"BRAKE",small);
            Rect steering=new Rect(x+90,y+85,120,3); Fill(steering,new Color(.3f,.35f,.4f));
            Fill(new Rect(steering.center.x+session.Inputs.steering*60-3,steering.y-3,6,9),accent);
            if(session.Inputs.brakeHold>.1f) Label(new Rect(x+160,y-25,150,22),"BRAKE HOLD",small,new Color(1,.6f,.1f));
        }
        void DrawMenu(float width,float height)
        {
            Fill(new Rect(0,0,width,height),new Color(.01f,.02f,.03f,.55f));
            float panelHeight=Mathf.Min(height-50,session.SettingsOpen?800:570);
            var panel=new Rect(width/2-280,(height-panelHeight)/2,560,panelHeight); Panel(panel);
            GUILayout.BeginArea(new Rect(panel.x+24,panel.y+20,panel.width-48,panel.height-40));
            GUILayout.Label(session.Initializing?"INITIALIZING FMU":!session.ModelReady?"RESET REQUIRED":session.Ready?"READY TO DRIVE":"PAUSED",title);
            GUILayout.Label(session.track.TrackName+" · Keyboard · EV practice",small);
            GUILayout.Space(14);
            GUI.enabled=session.ModelReady;
            if(GUILayout.Button(session.Ready?"Drive  [Enter]":"Resume  [Esc]",button,GUILayout.Height(42))) session.Resume();
            GUI.enabled=true;
            GUILayout.BeginHorizontal();
            if(GUILayout.Button("Reset to start",button)) session.ResetCar();
            if(GUILayout.Button(session.SettingsOpen?"Close settings":"Controls & settings",button)) session.SettingsOpen=!session.SettingsOpen;
            GUILayout.EndHorizontal();
            if(GUILayout.Button("Main menu",button)) session.ReturnToMenu();
            GUILayout.Space(10);
            if(session.SettingsOpen) DrawSettings();
            else
            {
                GUILayout.Label($"{Key(DriverAction.Throttle)} accelerate  ·  {Key(DriverAction.Brake)} brake  ·  {Key(DriverAction.Left)}/{Key(DriverAction.Right)} steer",text);
                GUILayout.Label($"{Key(DriverAction.Reverse)} selects reverse when supported and stopped. {Key(DriverAction.BrakeHold)} holds the brakes.",small);
                GUILayout.Label($"{Key(DriverAction.Neutral)} neutral / drive. {Key(DriverAction.Cockpit)} first person. {Key(DriverAction.Camera)} cycles views.",small);
                GUILayout.Label("Cross all checkpoints to complete a lap. Crossing a boundary invalidates it.",new GUIStyle(small){wordWrap=true});
                GUILayout.Space(12);
                ForceToggles();
                GUILayout.Space(8);
                if(GUILayout.Button(session.Recording?"Stop telemetry recording":"Record driver inputs & telemetry",button)) session.ToggleRecording();
                if(!string.IsNullOrEmpty(session.Message)) GUILayout.Label(session.Message,new GUIStyle(small){wordWrap=true});
            }
            GUILayout.EndArea();
        }
        void DrawSettings()
        {
            if(session.Binding.HasValue)
            {
                GUILayout.Label("Press a key for "+session.Binding.Value+". Esc cancels.",text);
                Event e=Event.current;
                if(e.type==EventType.KeyDown && e.keyCode!=KeyCode.None)
                {
                    if(e.keyCode==KeyCode.Escape) session.Binding=null;
                    else if(e.keyCode==KeyCode.Return || e.keyCode==KeyCode.Tab)
                        session.Notify("Enter and Tab are reserved for the menu.");
                    else if(session.Keyboard.Bind(session.Binding.Value,e.keyCode)) session.Binding=null;
                    else session.Notify("That key is already bound. Choose another key.");
                    e.Use();
                }
            }
            scroll=GUILayout.BeginScrollView(scroll);
            GUILayout.Label("SESSION",text);
            GUILayout.Label(session.ModelName,small);
            GUILayout.Label(session.MainMenu?"Loads when you start practice.":session.Initializing?"Loading vehicle model…":session.ModelReady?"Vehicle model ready":"Vehicle model needs a reset.",small);
            if(session.modelProvider is CompactFmuModelProvider fmu && fmu.layout==FmuVehicleLayout.LiteDIL)
                GUILayout.Label("Experimental · practice pauses if simulation falls behind.",new GUIStyle(small){wordWrap=true});
            if(session.modelProvider is CompactFmuModelProvider vehicle)
            {
                GUILayout.Space(12); GUILayout.Label("HANDWHEEL LIMIT",text);
                GUILayout.Label("Degrees from center in either direction · saved for this vehicle",small);
                GUILayout.BeginHorizontal();
                void Option(float radians)
                {
                    bool active=Mathf.Approximately(session.Keyboard.HandwheelLimitRadians,radians);
                    var old=GUI.backgroundColor;
                    if(active) GUI.backgroundColor=menuBlue;
                    string label=(radians*Mathf.Rad2Deg).ToString("0.##")+"°";
                    if(GUILayout.Button((active?"• ":"")+label,button,GUILayout.Height(34))) session.SetHandwheelLimit(radians);
                    GUI.backgroundColor=old;
                }
                Option(vehicle.maximumHandwheelRadians);
                Option(60*Mathf.Deg2Rad);
                Option(90*Mathf.Deg2Rad);
                Option(120*Mathf.Deg2Rad);
                GUILayout.EndHorizontal();
            }
            GUILayout.Space(12); GUILayout.Label("INSTRUMENTS",text);
            ForceToggles();
            GUILayout.Label("Tire use compares measured forces to a load-dependent MF5.2 ellipse at zero camber.",new GUIStyle(small){wordWrap=true});
            GUILayout.Space(12); GUILayout.Label("DRIVING VIEW",text);
            GUILayout.BeginHorizontal();
            foreach(DrivingView mode in Enum.GetValues(typeof(DrivingView)))
                if(GUILayout.Button((session.view.mode==mode?"• ":"")+mode,button))
                { session.view.SetMode(mode); session.Settings.cameraMode=(int)mode; }
            GUILayout.EndHorizontal(); GUILayout.Space(12);
            var settings=session.Settings;
            settings.steeringResponse=Slider("Steering response",settings.steeringResponse,.7f,6,"F1");
            settings.pedalResponse=Slider("Pedal response",settings.pedalResponse,2,12,"F1");
            settings.cameraFov=Slider("Vertical field of view",settings.cameraFov,40,100,"F0");
            settings.seatHeight=Slider("Cockpit eye height",settings.seatHeight,.25f,.75f,"F2");
            settings.seatForward=Slider("Cockpit fore / aft",settings.seatForward,-.5f,.1f,"F2");
            settings.volume=Slider("Audio volume",settings.volume,0,1,"F2");
            session.ApplySettings();
            GUILayout.Space(10); GUILayout.Label("KEY BINDINGS",text);
            foreach(var binding in settings.keys)
            {
                GUILayout.BeginHorizontal(); GUILayout.Label(binding.action.ToString(),text,GUILayout.Width(215));
                if(GUILayout.Button(binding.key.ToString(),button,GUILayout.Height(28))) session.Binding=binding.action;
                GUILayout.EndHorizontal();
            }
            GUILayout.Space(8);
            if(GUILayout.Button("Restore default controls & settings",button)) { session.Keyboard.Defaults(); session.SetHandwheelLimit(0); session.Binding=null; }
            if(!string.IsNullOrEmpty(session.Message)) GUILayout.Label(session.Message,new GUIStyle(small){wordWrap=true});
            if(!string.IsNullOrEmpty(session.RecordingPath)) GUILayout.Label("Telemetry: "+session.RecordingPath,new GUIStyle(small){wordWrap=true});
            GUILayout.EndScrollView();
        }
        float Slider(string name,float value,float low,float high,string format)
        {
            GUILayout.Label(name+"   "+value.ToString(format),small);
            var background=GUI.backgroundColor; GUI.backgroundColor=Color.white;
            float result=GUILayout.HorizontalSlider(value,low,high);
            GUI.backgroundColor=background; return result;
        }
        void DrawMap(Rect rect)
        {
            if(map==null || mappedPoints!=session.track.Points)
            { if(map!=null) Destroy(map); CreateMap(); }
            Panel(rect);
            float size=Mathf.Min(rect.width-20,rect.height-30);
            var area=new Rect(rect.center.x-size/2,rect.y+10,size,size);
            GUI.DrawTexture(area,map,ScaleMode.StretchToFill);
            Vector2 uv=MapPosition(session.MainMenu ? session.track.GridPosition : session.State.position);
            Fill(new Rect(area.x+uv.x*size-3,area.y+(1-uv.y)*size-3,7,7),accent);
            Label(new Rect(rect.x+12,rect.yMax-22,rect.width-24,20),$"{session.track.Length:F0} m  ·  {(session.track.HasCones?"CONE COURSE":"CLUB CIRCUIT")}",small);
        }
        Vector2 MapPosition(Vector3 position) => new Vector2(Mathf.InverseLerp(mapMin.x,mapMax.x,position.x),Mathf.InverseLerp(mapMin.y,mapMax.y,position.z));
        void CreateMap()
        {
            mappedPoints=session.track.Points;
            mapMin=new Vector2(float.MaxValue,float.MaxValue); mapMax=new Vector2(float.MinValue,float.MinValue);
            foreach(var p in session.track.Points)
            { mapMin=Vector2.Min(mapMin,new Vector2(p.x,p.z)); mapMax=Vector2.Max(mapMax,new Vector2(p.x,p.z)); }
            Vector2 center=(mapMin+mapMax)*.5f;
            float half=Mathf.Max(mapMax.x-mapMin.x,mapMax.y-mapMin.y)*.5f+12;
            mapMin=center-Vector2.one*half; mapMax=center+Vector2.one*half;
            map=new Texture2D(256,256,TextureFormat.RGBA32,false) {name="Circuit map"};
            var pixels=new Color32[256*256];
            for(int i=0;i<session.track.Points.Length;i++)
            {
                Vector2 a=MapPosition(session.track.Points[i])*255,b=MapPosition(session.track.Points[(i+1)%session.track.Points.Length])*255;
                int steps=Mathf.CeilToInt(Vector2.Distance(a,b));
                for(int j=0;j<=steps;j++)
                {
                    Vector2 p=Vector2.Lerp(a,b,j/(float)Mathf.Max(1,steps));
                    for(int dx=-2;dx<=2;dx++) for(int dy=-2;dy<=2;dy++)
                    { int x=(int)p.x+dx,y=(int)p.y+dy; if(x>=0&&x<256&&y>=0&&y<256) pixels[y*256+x]=new Color32(155,169,175,255); }
                }
            }
            map.SetPixels32(pixels); map.Apply();
        }
        static void Fill(Rect rect,Color color)
        { var old=GUI.color; GUI.color=color; GUI.DrawTexture(rect,Texture2D.whiteTexture); GUI.color=old; }
        void Panel(Rect rect) { Fill(rect,ink); }
        void Label(Rect rect,string value,GUIStyle style,Color? color=null)
        { var old=GUI.color; if(color.HasValue) GUI.color=color.Value; GUI.Label(rect,value,style); GUI.color=old; }
        void Meter(Rect rect,float value,Color color) { Fill(rect,new Color(.2f,.25f,.28f)); Fill(new Rect(rect.x,rect.y,rect.width*Mathf.Clamp01(value),rect.height),color); }
        void OnDisable() { DisposeDesign(); }
        void OnDestroy() { DisposeDesign(); if(forceRing!=null) Destroy(forceRing); if(map!=null) Destroy(map); if(menuCorners!=null) Destroy(menuCorners); }
    }
}
