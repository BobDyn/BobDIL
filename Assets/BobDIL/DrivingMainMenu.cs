using System.Collections.Generic;
using UnityEngine;

namespace BobDIL
{
    public sealed partial class DrivingHud
    {
        // Shared palette and typography with bobdyn.com. These assets are bundled
        // locally; the menu never needs a web connection.
        static readonly Color menuBackground=new Color32(14,17,22,255),menuSurface=new Color32(19,23,32,255),
            menuBlue=new Color32(78,161,255,255),menuWhite=new Color32(236,238,241,255),
            menuMuted=new Color32(161,167,178,255),menuRule=new Color32(41,46,54,255);
        readonly Dictionary<TextAsset,string> courseNames=new Dictionary<TextAsset,string>();
        readonly Dictionary<TextAsset,string> courseDescriptions=new Dictionary<TextAsset,string>();
        Vector2 menuScroll;
        GUIStyle menuHeading,menuCopy,menuSmall,menuSection,menuAction,menuRounded;
        Texture2D menuCorners,menuMascot;
        void MenuStyles()
        {
            if(menuHeading!=null) return;
            var font=Resources.Load<Font>("Menu/Inter");
            menuMascot=Resources.Load<Texture2D>("Menu/BobDyn");
            menuCopy=new GUIStyle(text) {font=font,fontSize=14,wordWrap=true,padding=new RectOffset()};
            menuCopy.normal.textColor=menuWhite;
            menuSmall=new GUIStyle(menuCopy) {fontSize=12}; menuSmall.normal.textColor=menuMuted;
            menuHeading=new GUIStyle(menuCopy) {fontSize=48,fontStyle=FontStyle.Bold,wordWrap=false};
            menuSection=new GUIStyle(menuCopy) {fontSize=17,fontStyle=FontStyle.Bold};
            menuAction=new GUIStyle(menuCopy) {alignment=TextAnchor.MiddleCenter,fontStyle=FontStyle.Bold};
            menuCorners=new Texture2D(32,32,TextureFormat.RGBA32,false) {name="Menu rounded surface",hideFlags=HideFlags.HideAndDontSave};
            var pixels=new Color[32*32];
            for(int y=0;y<32;y++) for(int x=0;x<32;x++)
            {
                float dx=Mathf.Max(3.5f-x,x-27.5f),dy=Mathf.Max(3.5f-y,y-27.5f);
                float distance=new Vector2(Mathf.Max(0,dx),Mathf.Max(0,dy)).magnitude;
                pixels[y*32+x]=new Color(1,1,1,Mathf.Clamp01(4-distance));
            }
            menuCorners.SetPixels(pixels); menuCorners.Apply();
            menuRounded=new GUIStyle {border=new RectOffset(4,4,4,4)};
            menuRounded.normal.background=menuCorners;
        }
        void MenuSurface(Rect rect,Color color)
        {
            if(Event.current.type!=EventType.Repaint) return;
            var old=GUI.color; GUI.color=color; menuRounded.Draw(rect,GUIContent.none,false,false,false,false); GUI.color=old;
        }
        bool MenuAction(Rect rect,string label,bool primary=false)
        {
            bool hover=GUI.enabled && rect.Contains(Event.current.mousePosition);
            MenuSurface(rect,primary?(hover?new Color32(107,182,255,255):menuBlue):(hover?new Color32(44,53,67,255):new Color32(32,39,50,255)));
            bool click=GUI.Button(rect,GUIContent.none,GUIStyle.none);
            Label(rect,label,menuAction,GUI.enabled?Color.white:menuMuted); return click;
        }
        bool MenuChoice(string name,string description,bool selected,float height=70)
        {
            var rect=GUILayoutUtility.GetRect(0,height,GUILayout.ExpandWidth(true));
            bool hover=rect.Contains(Event.current.mousePosition);
            MenuSurface(rect,selected?new Color32(42,71,106,255):hover?new Color32(48,57,70,255):menuRule);
            MenuSurface(new Rect(rect.x+1,rect.y+1,rect.width-2,rect.height-2),selected?new Color32(24,38,57,255):hover?new Color32(26,32,43,255):menuSurface);
            bool clicked=GUI.Button(rect,GUIContent.none,GUIStyle.none);
            Label(new Rect(rect.x+14,rect.y+12,rect.width-44,22),name,menuCopy,selected?new Color32(157,199,255,255):menuWhite);
            if(selected) Label(new Rect(rect.xMax-27,rect.y+12,20,22),"•",menuCopy,menuBlue);
            if(!string.IsNullOrEmpty(description)) Label(new Rect(rect.x+14,rect.y+36,rect.width-28,height-39),description,menuSmall);
            GUILayout.Space(8); return clicked;
        }
        DrivingMenuPage lastMenuPage;
        void DrawMainMenu(float width,float height)
        {
            MenuStyles();
            bool home=session.MenuPage==DrivingMenuPage.Home && !session.SettingsOpen;
            Fill(new Rect(0,0,width,height),menuBackground);
            if(home)
            {
                EnsureDesign();
                designPreview.SetBodyworkVisible(true);
                if(previewRevision!=design.Revision) { designPreview.Rebuild(design.Frame); previewRevision=design.Revision; }
                bool wide=width>=1000;
                var hero=wide?new Rect(310,65,width-310,height-154):new Rect(0,300,width,height-389);
                float distance=designPreview.Distance; designPreview.Distance=4.3f;
                designPreview.Prepare(Mathf.RoundToInt(hero.width*scale),Mathf.RoundToInt(hero.height*scale));
                if(Event.current.type==EventType.Repaint) { designPreview.RenderIfChanged(); GUI.DrawTexture(hero,designPreview.Texture); }
                designPreview.Distance=distance;
            }
            float margin=width<700?24:48,contentWidth=Mathf.Min(1120,width-margin*2),left=(width-contentWidth)/2;
            Fill(new Rect(0,0,width,65),menuBackground);
            if(menuMascot!=null) GUI.DrawTexture(new Rect(left,16,27,32),menuMascot,ScaleMode.ScaleToFit,true);
            Label(new Rect(left+37,21,180,28),"BobDyn / BobDIL",menuSection);
            if(!home && MenuAction(new Rect(left+contentWidth-196,16,134,34),"Home")) session.NavigateMenu(DrivingMenuPage.Home);
            if(MenuAction(new Rect(left+contentWidth-52,16,52,34),"Quit")) Quit();
            Fill(new Rect(left,64,contentWidth,1),menuRule);
            if(session.SettingsOpen) { DrawMainSettings(left,contentWidth,height); return; }
            if(session.MenuPage==DrivingMenuPage.Design) { DrawFrameDesigner(width,height); return; }
            if(lastMenuPage!=session.MenuPage) { menuScroll=Vector2.zero; lastMenuPage=session.MenuPage; }
            if(home) { DrawMenuHome(left,contentWidth,height); return; }

            Label(new Rect(left,94,contentWidth,48),session.MenuPage.ToString(),new GUIStyle(menuHeading){fontSize=32});
            float bottom=height-106;
            GUILayout.BeginArea(new Rect(left,166,contentWidth,Mathf.Max(80,bottom-182)));
            menuScroll=GUILayout.BeginScrollView(menuScroll);
            switch(session.MenuPage)
            {
                case DrivingMenuPage.Drive: DrawDrivePage(contentWidth); break;
                case DrivingMenuPage.Garage: DrawGaragePage(contentWidth); break;
            }
            GUILayout.EndScrollView(); GUILayout.EndArea();
            Fill(new Rect(left,bottom,contentWidth,1),menuRule);
            if(MenuAction(new Rect(left,bottom+22,120,44),"←  Home")) session.NavigateMenu(DrivingMenuPage.Home);
            if(session.MenuPage==DrivingMenuPage.Drive)
            {
                GUI.enabled=session.modelProvider!=null;
                if(MenuAction(new Rect(left+contentWidth-210,bottom+22,210,44),"Start practice   →",true)) session.StartPractice();
                GUI.enabled=true;
                Label(new Rect(left+contentWidth-210,bottom+72,210,22),"Enter to start",new GUIStyle(menuSmall){alignment=TextAnchor.MiddleCenter});
            }
            if(!string.IsNullOrEmpty(session.Message)) Label(new Rect(left+138,bottom+22,Mathf.Max(100,contentWidth-360),62),session.Message,menuSmall);
        }
        void DrawMenuHome(float left,float width,float height)
        {
            bool wide=Screen.width/scale>=1000;
            float panelWidth=Mathf.Min(248,width),top=130;
            if(wide)
            {
                Label(new Rect(left,top-8,panelWidth,24),"DRIVER IN THE LOOP",menuSmall);
                DrawMenuWordmark(new Rect(left,top+20,panelWidth,72));
                float y=top+112;
                if(MenuAction(new Rect(left,y,panelWidth,46),"Drive",true)) session.NavigateMenu(DrivingMenuPage.Drive);
                if(MenuAction(new Rect(left,y+58,panelWidth,42),"Garage")) session.NavigateMenu(DrivingMenuPage.Garage);
                if(MenuAction(new Rect(left,y+112,panelWidth,42),"Design")) session.NavigateMenu(DrivingMenuPage.Design);
                if(MenuAction(new Rect(left,y+166,panelWidth,42),"Settings")) session.SettingsOpen=true;
            }
            else
            {
                Label(new Rect(left,100,width,24),"DRIVER IN THE LOOP",menuSmall);
                DrawMenuWordmark(new Rect(left,128,width,72));
                float w=(width-30)/4,y=224;
                if(MenuAction(new Rect(left,y,w,44),"Drive",true)) session.NavigateMenu(DrivingMenuPage.Drive);
                if(MenuAction(new Rect(left+w+10,y,w,44),"Garage")) session.NavigateMenu(DrivingMenuPage.Garage);
                if(MenuAction(new Rect(left+2*(w+10),y,w,44),"Design")) session.NavigateMenu(DrivingMenuPage.Design);
                if(MenuAction(new Rect(left+3*(w+10),y,w,44),"Settings")) session.SettingsOpen=true;
            }
            Fill(new Rect(0,height-89,Screen.width/scale,89),menuBackground);
            Label(new Rect(left,height-72,width,24),"FORMULA STUDENT EV  /  "+session.visuals.Frame.kind.ToUpperInvariant(),menuCopy);
            Label(new Rect(left,height-43,width,24),session.track.TrackName+"  ·  Enter to choose a course",menuSmall);
        }
        void DrawDrivePage(float width)
        {
            GUILayout.Label(session.ModelName,menuSection);
            if(session.modelProvider is CompactFmuModelProvider choice && choice.saved!=null)
                GUILayout.Label(choice.saved.Description,menuSmall);
            GUILayout.Space(6);
            var change=GUILayoutUtility.GetRect(160,34,GUILayout.Width(160));
            if(MenuAction(change,"Change vehicle")) session.NavigateMenu(DrivingMenuPage.Garage);
            GUILayout.Space(24); GUILayout.Label("Course",menuSection); GUILayout.Space(12);
            bool wide=width>=850;
            if(wide) GUILayout.BeginHorizontal();
            GUILayout.BeginVertical(GUILayout.Width(wide?(width-48)/2:width-20));
            if(session.Catalog!=null)
                foreach(var course in session.Catalog.courses)
                {
                    if(course==null) continue;
                    if(!courseNames.TryGetValue(course,out string name))
                    {
                        var config=TrackConfig.Read(course.text);
                        name=config.name; courseNames[course]=name;
                        courseDescriptions[course]=config.IndependentMarkers
                            ? $"Endurance · {config.markers.Length} cones from the SAE drawing"
                            : config.environment=="michigan" ? $"Endurance · {config.cones1.Length} paired gates from BobSim"
                            : config.environment=="speedway" ? "Campus preview" : "Parking lot · cone course";
                    }
                    if(MenuChoice(name,courseDescriptions[course],session.track.coneMap==course)) session.SelectCourse(course);
                }
            if(MenuChoice("Club circuit","Circuit & kerbs",session.track.coneMap==null)) session.SelectCourse(null);
            GUILayout.EndVertical();
            if(wide) GUILayout.Space(24); else GUILayout.Space(12);
            GUILayout.BeginVertical(GUILayout.Width(wide?(width-48)/2:width-20));
            DrawMenuCourse(GUILayoutUtility.GetRect(0,180,GUILayout.ExpandWidth(true)));
            GUILayout.EndVertical();
            if(wide) GUILayout.EndHorizontal();
            if(session.track.Config?.environment=="speedway")
            {
                GUILayout.Space(14);
                GUILayout.Label("Map: UT Austin / TRecs LIS · © OpenStreetMap contributors (ODbL)",menuSmall);
                GUILayout.Label("Terrain: USGS 3DEP (2017). Hills are visual; current vehicle dynamics use a flat road.",menuSmall);
                var credit=GUILayoutUtility.GetRect(200,24,GUILayout.Width(200));
                if(MenuAction(credit,"Map data attribution ↗")) Application.OpenURL("https://www.openstreetmap.org/copyright");
            }
        }
        void DrawGaragePage(float width)
        {
            GUILayout.BeginVertical(GUILayout.Width(Mathf.Min(650,width-20)));
            GarageImport();
            GUILayout.Space(18);
            if(session.SavedModels.Count>0)
            {
                GUILayout.Label("Saved vehicles",menuSection); GUILayout.Space(10);
                foreach(var saved in session.SavedModels)
                    if(MenuChoice(saved.DisplayName,saved.saved.Description,saved==session.modelProvider,72)) session.SelectVehicle(saved);
                GUILayout.Space(12);
            }
            GUILayout.Label("Built-in models",menuSection); GUILayout.Space(12);
            if(session.Catalog!=null)
                foreach(var provider in session.Catalog.models)
                    if(provider!=null && MenuChoice(provider.DisplayName,ModelDescription(provider),provider==session.modelProvider,82)) session.SelectVehicle(provider);
            GUILayout.Space(20); GUILayout.Label("Shared visual model",menuSection); GUILayout.Space(8);
            GUILayout.Label("Imported FMUs supply the physics. Bodywork and wheel locations use the configured visual model.",menuSmall);
            GUILayout.Label(session.visuals.Vehicle?.name ?? "No vehicle configuration",menuCopy);
            var frame=session.visuals.Frame;
            if(frame!=null) GUILayout.Label(frame.name+" · "+frame.kind,menuSmall);
            GUILayout.Space(20);
            var drive=GUILayoutUtility.GetRect(180,44,GUILayout.Width(180));
            if(MenuAction(drive,"Choose course   →",true)) session.NavigateMenu(DrivingMenuPage.Drive);
            GUILayout.EndVertical();
        }
        void DrawMenuWordmark(Rect rect)
        {
            // A lightweight text gradient, matching the website's blue wordmark.
            float x=rect.x;
            const string word="BobDIL";
            for(int i=0;i<word.Length;i++)
            {
                string letter=word[i].ToString(); float w=menuHeading.CalcSize(new GUIContent(letter)).x;
                Label(new Rect(x,rect.y,w+4,rect.height),letter,menuHeading,Color.Lerp(new Color32(107,182,255,255),new Color32(37,99,235,255),i/(float)(word.Length-1)));
                x+=w-2;
            }
        }
        void DrawMenuCourse(Rect rect)
        {
            if(map==null || mappedPoints!=session.track.Points) { if(map!=null) Destroy(map); CreateMap(); }
            MenuSurface(rect,menuSurface);
            float size=rect.height-30;
            var area=new Rect(rect.x+10,rect.y+8,size,size);
            var old=GUI.color; GUI.color=menuBlue; GUI.DrawTexture(area,map); GUI.color=old;
            Vector2 uv=MapPosition(session.track.GridPosition);
            Fill(new Rect(area.x+uv.x*size-3,area.y+(1-uv.y)*size-3,6,6),menuWhite);
            Label(new Rect(rect.x+size+22,rect.y+32,rect.width-size-30,28),$"{session.track.Length/1000f:F2} km",menuSection);
            Label(new Rect(rect.x+size+22,rect.y+67,rect.width-size-30,52),"Closed circuit\nStart / finish in white",menuSmall);
        }
        static string ModelDescription(DrivingModelProvider provider)
        {
            if(provider is SimpleEvModelProvider) return "Prototype EV · quick controls testing";
            if(provider is CompactFmuModelProvider fmu)
                return fmu.layout==FmuVehicleLayout.LiteDIL ? "Full EV · stabilizer bars · clutch LSD" : "Chassis & tires · ideal wheel torque";
            return "Configured vehicle dynamics";
        }
        void DrawMainSettings(float left,float width,float height)
        {
            Label(new Rect(left,91,width,48),"Settings",new GUIStyle(menuHeading){fontSize=32});
            Label(new Rect(left,146,width,26),"Controls, camera and session status.",menuCopy,menuMuted);
            float panelWidth=Mathf.Min(720,width);
            MenuSurface(new Rect(left,194,panelWidth,height-288),menuSurface);
            GUILayout.BeginArea(new Rect(left+24,214,panelWidth-48,height-328));
            // Reuse the settings behavior with the same flat typography and controls.
            var oldText=text; var oldSmall=small; var oldButton=button;
            text=menuCopy; small=menuSmall;
            button=new GUIStyle(menuAction) {padding=new RectOffset(12,12,8,8),border=new RectOffset(4,4,4,4)};
            button.normal.background=menuCorners; button.normal.textColor=menuWhite;
            var oldBackground=GUI.backgroundColor; GUI.backgroundColor=new Color32(44,53,67,255);
            DrawSettings();
            GUI.backgroundColor=oldBackground; text=oldText; small=oldSmall; button=oldButton;
            GUILayout.EndArea();
            if(MenuAction(new Rect(left,height-72,210,44),"←  Back")) session.CloseSettings();
            Label(new Rect(left+230,height-61,width-230,25),"Esc to return",menuSmall);
        }
        public void Quit()
        {
            session.ReturnToMenu(); session.Keyboard.Save();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying=false;
#else
            Application.Quit();
#endif
        }
    }
}
