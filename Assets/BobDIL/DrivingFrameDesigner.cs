using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace BobDIL
{
    public sealed partial class DrivingHud
    {
        FrameDesignDocument design;
        FrameDesignPreview designPreview;
        Texture2D nodeDot;
        int previewRevision=-1;
        readonly List<string> connection=new List<string>();
        readonly List<DesignPick> designPicks=new List<DesignPick>();
        string selectedPoint,selectedMember,hoverPoint,designMessage,designVersion;
        bool connectTool=false,addNode,manualNode=true,showHardpoints=true,showFrameNodes=true,designDragging;
        bool showDesignPoints,showDesignTable;
        bool showDesignBodywork;
        string nodeName="",sourceSearch="",nodeSource,diameterText="0.025";
        readonly string[] coordinates={"0","0","0"};
        Vector2 designScroll,sourceScroll;
        GUIStyle designField;
        struct DesignPick { public string key; public Vector2 screen; public float depth; }
        void EnsureDesign()
        {
            if(designPreview!=null) return;
            if(design==null)
            {
                design=new FrameDesignDocument(session.visuals.Vehicle,session.visuals.Frame);
                designVersion=FrameDesignStore.Version(FrameDesignStore.DirectoryFor(session.visuals.vehicleConfig));
            }
            designPreview=new FrameDesignPreview(session.visuals,session.view.GetComponent<Camera>());
            designPreview.Rebuild(design.Frame);previewRevision=design.Revision;
            nodeDot=new Texture2D(32,32,TextureFormat.RGBA32,false) {name="Design point",hideFlags=HideFlags.HideAndDontSave};
            var pixels=new Color[32*32];
            for(int y=0;y<32;y++) for(int x=0;x<32;x++)
                pixels[y*32+x]=new Color(1,1,1,Mathf.Clamp01(15.5f-Vector2.Distance(new Vector2(x,y),new Vector2(15.5f,15.5f))));
            nodeDot.SetPixels(pixels); nodeDot.Apply();
            designField=new GUIStyle(GUI.skin.textField) {font=menuCopy.font,fontSize=14,padding=new RectOffset(8,8,6,6)};
            designField.normal.textColor=menuWhite;
        }
        void DesignEdit(Action action)
        {
            try { action(); designMessage=null; }
            catch(Exception error) { designMessage=error.Message; }
        }
        void SaveDesign()
        {
            if(!CommitDesignCell()) return;
            DesignEdit(()=> {
                string path=FrameDesignStore.DirectoryFor(session.visuals.vehicleConfig);
                FrameDesignStore.Save(path,design,designVersion); designVersion=FrameDesignStore.Version(path);
                session.visuals.UseFrame(design.Frame);
                designMessage="Saved. Frame applied to the vehicle.";
            });
        }
        void DrawFrameDesigner(float width,float height)
        {
            EnsureDesign();
            HandleDesignTableKeys(Event.current);
            connection.RemoveAll(key=>key.StartsWith("h:",StringComparison.Ordinal)?!design.Hardpoints.ContainsKey(key.Substring(2)):!design.Positions.ContainsKey(key.Substring(2)));
            float left=24,side=Mathf.Min(224,width*.28f),top=126,bottom=height-48;
            float sheetHeight=showDesignTable?Mathf.Min(228,height*.27f):42,sheetTop=bottom-sheetHeight-12;
            var viewport=new Rect(left+side+12,top,width-side-52,sheetTop-top-12);
            Fill(new Rect(0,65,width,height-65),menuBackground);
            Label(new Rect(left,80,180,34),"Frame design",menuSection);
            float actions=width-246;
            GUI.enabled=design.CanUndo; if(MenuAction(new Rect(actions,79,65,32),"Undo")) RestoreDesignHistory(false);
            GUI.enabled=design.CanRedo; if(MenuAction(new Rect(actions+73,79,65,32),"Redo")) RestoreDesignHistory(true);
            GUI.enabled=true;
            if(MenuAction(new Rect(actions+146,79,80,32),design.Dirty?"Save •":"Save",true)) SaveDesign();
            if(previewRevision!=design.Revision) { designPreview.Rebuild(design.Frame); previewRevision=design.Revision; }
            designPreview.SetBodyworkVisible(showDesignBodywork);
            designPreview.Prepare(Mathf.RoundToInt(viewport.width*scale),Mathf.RoundToInt(viewport.height*scale));
            if(Event.current.type==EventType.Repaint) { designPreview.RenderIfChanged(); GUI.DrawTexture(viewport,designPreview.Texture); }
            HandleDesignViewport(viewport);
            DrawDesignPoints(viewport);
            MenuSurface(new Rect(left,top,side,sheetTop-top-12),menuSurface);
            GUILayout.BeginArea(new Rect(left+14,top+14,side-28,sheetTop-top-40));
            designScroll=GUILayout.BeginScrollView(designScroll);
            DrawDesignInspector();
            GUILayout.EndScrollView(); GUILayout.EndArea();
            if(showDesignTable) DrawDesignTable(new Rect(left,sheetTop,width-48,sheetHeight));
            else
            {
                Fill(new Rect(left,sheetTop,width-48,1),menuRule);
                Label(new Rect(left,sheetTop+12,260,24),$"NODES   {design.Frame.nodes.Count}     /     {design.Frame.tubes.Count} TUBES",menuSmall);
                if(MenuAction(new Rect(width-174,sheetTop+6,150,30),"Open node table  ↑")) showDesignTable=true;
            }
            Fill(new Rect(left,bottom,width-40,1),menuRule);
            string status=designMessage ?? (connection.Count>0 ? (design.Frame.kind=="spaceframe"?"Pick the second point":"Pick "+(3-connection.Count)+" more point(s)")+" · Esc cancels" : "Right-drag to orbit   ·   Scroll to zoom");
            Label(new Rect(left,bottom+10,width-40,44),status,menuSmall);
            HandleDesignKeys();
        }
        void DrawDesignInspector()
        {
            showDesignBodywork=GUILayout.Toggle(showDesignBodywork,"Show bodywork",menuCopy);
            GUILayout.Space(8);
            GUILayout.BeginHorizontal();
            if(DesignButton("Inspect",!connectTool)) { connectTool=false; connection.Clear(); }
            if(DesignButton("Connect",connectTool)) { connectTool=true; showDesignPoints=true; connection.Clear(); }
            GUILayout.EndHorizontal(); GUILayout.Space(10);
            GUILayout.BeginHorizontal();
            if(DesignButton("Tubes",design.Frame.kind=="spaceframe")) DesignEdit(()=> { design.Edit(f=>f.kind="spaceframe"); connection.Clear(); });
            if(DesignButton("Panels",design.Frame.kind=="monocoque")) DesignEdit(()=> { design.Edit(f=>f.kind="monocoque"); connection.Clear(); });
            GUILayout.EndHorizontal();
            GUILayout.Space(10);
            if(connectTool)
            {
                GUILayout.Label(design.Frame.kind=="spaceframe"?"Click two points to add a tube.":"Click three points to add a panel.",menuSmall);
                if(design.Frame.kind=="spaceframe") { GUILayout.Space(8); GUILayout.Label("Tube diameter (m)",menuSmall); diameterText=DesignText("diameter",diameterText); }
            }
            GUILayout.Space(12);
            showDesignPoints=GUILayout.Toggle(showDesignPoints,(showDesignPoints?"●  ":"○  ")+"Show nodes",menuCopy);
            if(showDesignPoints)
            {
            showHardpoints=GUILayout.Toggle(showHardpoints,(showHardpoints?"●  ":"○  ")+"Hardpoints",menuCopy);
            showFrameNodes=GUILayout.Toggle(showFrameNodes,(showFrameNodes?"●  ":"○  ")+"Frame nodes",menuCopy);
            }
            GUILayout.Space(14);
            if(DesignButton(addNode?"Cancel new node":"+ Add node"))
            {
                addNode=!addNode; connection.Clear();
                if(addNode) { showDesignPoints=true; nodeName=design.NextNodeId; nodeSource=selectedPoint; manualNode=selectedPoint==null; }
            }
            if(addNode) { DrawAddDesignNode(); return; }
            GUILayout.Space(14);
            if(selectedPoint!=null)
            {
                bool hardpoint=selectedPoint.StartsWith("h:",StringComparison.Ordinal);
                string id=selectedPoint.Substring(2);
                if((hardpoint && !design.Hardpoints.ContainsKey(id)) || (!hardpoint && !design.Positions.ContainsKey(id))) { selectedPoint=null; return; }
                GUILayout.Label(hardpoint?"Hardpoint":"Frame node",menuSection); GUILayout.Space(8);
                GUILayout.Label(id,menuCopy);
                var xyz=ConfigGeometry.Modelica(design.Point(selectedPoint));
                GUILayout.Space(8); GUILayout.Label($"X {xyz[0]:F3}   Y {xyz[1]:F3}   Z {xyz[2]:F3}",menuSmall);
                GUILayout.Label("Metres · X forward / Y left / Z up",menuSmall);
                if(!hardpoint)
                {
                    var node=design.Frame.nodes.First(n=>n.id==id);
                    GUILayout.Space(10);
                    if(!string.IsNullOrEmpty(node.hardpoint)) GUILayout.Label("Linked to "+node.hardpoint,menuSmall);
                    else
                    {
                        GUILayout.Label("Edit XYZ in the node table below.",menuSmall);
                    }
                    if(!string.IsNullOrEmpty(node.hardpoint) && DesignButton("Make independent")) DesignEdit(()=>design.Edit(f=> {
                        var n=f.nodes.First(v=>v.id==id); n.hardpoint=null; n.position_m=xyz;
                    }));
                    GUILayout.Space(12);
                    if(DesignButton("Remove node & connections")) DesignEdit(()=> { design.RemoveNode(id); selectedPoint=null; connection.Clear(); });
                }
                if(DesignButton(hardpoint?"Add referenced node":"Add node from this point"))
                { addNode=true; manualNode=false; nodeName=design.NextNodeId; nodeSource=selectedPoint; connection.Clear(); }
            }
            else if(selectedMember!=null)
            {
                GUILayout.Label(design.Frame.kind=="spaceframe"?"Tube":"Panel",menuSection);
                GUILayout.Label(selectedMember,menuSmall);
                if(DesignButton("Remove connection")) DesignEdit(()=> {
                    design.Edit(f=> { if(f.kind=="spaceframe") f.tubes.RemoveAll(t=>t.id==selectedMember); else f.panels.RemoveAll(p=>p.id==selectedMember); }); selectedMember=null;
                });
            }
            else GUILayout.Label("Orbit to inspect the vehicle. Show nodes to select a point, or connect points to build your frame.",menuSmall);
            DrawFrameFinish();
            GUILayout.Space(24);
            GUILayout.Label($"{design.Frame.nodes.Count} nodes · {design.Frame.tubes.Count} tubes · {design.Frame.panels.Count} panels",menuSmall);
            if(design.Dirty) GUILayout.Label("Unsaved edits stay here until you save or close BobDIL.",menuSmall);
            GUILayout.Space(24);
            GUILayout.Label("VIEW",menuSmall); GUILayout.Space(8);
            GUILayout.BeginHorizontal();
            if(DesignButton("3/4")) designPreview.SetView(new Vector3(8,38,0));
            if(DesignButton("Side")) designPreview.SetView(new Vector3(0,90,0));
            if(DesignButton("Top")) designPreview.SetView(new Vector3(90,0,0));
            GUILayout.EndHorizontal();
        }
        bool DesignButton(string label,bool selected=false)
        {
            var rect=GUILayoutUtility.GetRect(0,34,GUILayout.ExpandWidth(true));
            bool clicked=MenuAction(rect,label,selected); GUILayout.Space(5); return clicked;
        }
        string DesignText(string name,string value)
        { GUI.SetNextControlName("design-"+name); return GUILayout.TextField(value,designField,GUILayout.Height(32)); }
        void DrawXYZ()
        {
            GUILayout.Label("Position (m) · X forward / Y left / Z up",menuSmall);
            for(int i=0;i<3;i++)
            {
                GUILayout.BeginHorizontal(); GUILayout.Label("XYZ"[i].ToString(),menuCopy,GUILayout.Width(18));
                coordinates[i]=DesignText("xyz"+i,coordinates[i]); GUILayout.EndHorizontal();
            }
        }
        static float Number(string value)
        {
            if(!float.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out float result) || !ConfigGeometry.Finite(result))
                throw new ArgumentException("Enter a finite number using a decimal point.");
            return result;
        }
        Vector3 ReadXYZ() => new Vector3(Number(coordinates[0]),Number(coordinates[1]),Number(coordinates[2]));
        void SetSelectedPoint(string key)
        {
            selectedPoint=key; selectedMember=null;
            SelectSheetPoint(key);
            var xyz=ConfigGeometry.Modelica(design.Point(key));
            for(int i=0;i<3;i++) coordinates[i]=xyz[i].ToString("R",CultureInfo.InvariantCulture);
        }
        void DrawAddDesignNode()
        {
            GUILayout.Space(14); GUILayout.Label("New node",menuSection); GUILayout.Space(8);
            nodeName=DesignText("name",nodeName);
            GUILayout.BeginHorizontal();
            if(DesignButton("Reference",!manualNode)) manualNode=false;
            if(DesignButton("XYZ",manualNode)) manualNode=true;
            GUILayout.EndHorizontal();
            if(manualNode) DrawXYZ();
            else
            {
                GUILayout.Label("Pick a point in the view or search below.",menuSmall);
                sourceSearch=DesignText("search",sourceSearch);
                sourceScroll=GUILayout.BeginScrollView(sourceScroll,GUILayout.Height(150));
                foreach(var point in design.Hardpoints)
                    DrawSourceChoice("h:"+point.Key,"H  "+point.Key);
                foreach(var node in design.Frame.nodes)
                    DrawSourceChoice("n:"+node.id,"N  "+node.id);
                GUILayout.EndScrollView();
                if(nodeSource!=null)
                {
                    GUILayout.Space(6); GUILayout.Label(nodeSource.Substring(2),menuSmall);
                    bool linked=nodeSource.StartsWith("h:",StringComparison.Ordinal) || design.Frame.nodes.Any(n=>"n:"+n.id==nodeSource&&!string.IsNullOrEmpty(n.hardpoint));
                    GUILayout.Label(linked?"Linked to the vehicle hardpoint.":"Copies this frame node's position.",menuSmall);
                }
            }
            GUILayout.Space(10); GUI.enabled=manualNode || nodeSource!=null;
            if(DesignButton("Add node",true)) DesignEdit(()=> {
                design.AddNode(nodeName,manualNode?null:nodeSource,manualNode?ReadXYZ():Vector3.zero);
                SetSelectedPoint("n:"+nodeName.Trim()); addNode=false;
            });
            GUI.enabled=true;
        }
        void DrawSourceChoice(string key,string label)
        {
            if(!label.ToLowerInvariant().Contains(sourceSearch.ToLowerInvariant())) return;
            var style=new GUIStyle(menuSmall){wordWrap=true,alignment=TextAnchor.MiddleLeft};
            var rect=GUILayoutUtility.GetRect(new GUIContent(label),style,GUILayout.ExpandWidth(true),GUILayout.MinHeight(32));
            if(nodeSource==key) Fill(rect,new Color(.12f,.22f,.34f));
            if(GUI.Button(rect,label,style)) { nodeSource=key; SetSelectedPoint(key); }
        }
        void HandleDesignKeys()
        {
            var e=Event.current;
            if(e.type!=EventType.KeyDown) return;
            if(e.keyCode==KeyCode.Escape)
            {
                if(!string.IsNullOrEmpty(GUI.GetNameOfFocusedControl())) GUI.FocusControl(null);
                else if(connection.Count>0) connection.Clear();
                else if(addNode) addNode=false;
                else session.NavigateMenu(DrivingMenuPage.Home);
                e.Use();
            }
            if((e.control||e.command) && e.keyCode==KeyCode.S) { SaveDesign(); e.Use(); }
            if((e.control||e.command) && e.keyCode==KeyCode.Z && string.IsNullOrEmpty(GUI.GetNameOfFocusedControl()))
            { RestoreDesignHistory(e.shift); e.Use(); }
        }
        void HandleDesignViewport(Rect rect)
        {
            var e=Event.current;
            Vector2 viewport=new Vector2((e.mousePosition.x-rect.x)/rect.width,1-(e.mousePosition.y-rect.y)/rect.height);
            if(e.type==EventType.MouseDown && rect.Contains(e.mousePosition) && e.button==1)
            { GUI.FocusControl(null); designPreview.BeginOrbit(viewport); designDragging=true; e.Use(); }
            if(e.type==EventType.MouseDrag && designDragging)
            { designPreview.Orbit(viewport); e.Use(); }
            if(e.type==EventType.MouseUp && e.button==1) designDragging=false;
            if(e.type==EventType.ScrollWheel && rect.Contains(e.mousePosition))
            { designPreview.Distance=Mathf.Clamp(designPreview.Distance*Mathf.Exp(e.delta.y*.06f),.6f,15); e.Use(); }
        }
        void DrawDesignPoints(Rect rect)
        {
            designPicks.Clear();
            if(!showDesignPoints) return;
            var anchored=new HashSet<string>(design.Frame.nodes.Where(n=>!string.IsNullOrEmpty(n.hardpoint)).Select(n=>n.hardpoint));
            if(showHardpoints) foreach(var point in design.Hardpoints)
                if(!showFrameNodes || !anchored.Contains(point.Key)) AddDesignPick("h:"+point.Key,point.Value,rect);
            if(showFrameNodes) foreach(var node in design.Frame.nodes) AddDesignPick("n:"+node.id,design.Positions[node.id],rect);
            var mouse=Event.current.mousePosition; hoverPoint=null; float best=12*12,depth=float.MaxValue;
            if(rect.Contains(mouse)) foreach(var pick in designPicks)
            {
                float distance=(pick.screen-mouse).sqrMagnitude;
                if(distance<best-1 || (Mathf.Abs(distance-best)<1 && pick.depth<depth)) { best=distance; depth=pick.depth; hoverPoint=pick.key; }
            }
            foreach(var pick in designPicks.OrderByDescending(p=>p.depth))
            {
                bool hot=pick.key==hoverPoint,chosen=connection.Contains(pick.key)||pick.key==selectedPoint;
                bool hardpoint=pick.key.StartsWith("h:",StringComparison.Ordinal) || design.Frame.nodes.Any(n=>"n:"+n.id==pick.key&&!string.IsNullOrEmpty(n.hardpoint));
                Color color=hardpoint?new Color(.36f,.65f,.95f):new Color(.72f,.78f,.86f);
                if(hot||chosen)
                {
                    DrawDesignDot(pick.screen,hot?18:13,new Color(color.r,color.g,color.b,.10f));
                    DrawDesignDot(pick.screen,hot?12:9,new Color(color.r,color.g,color.b,.25f));
                }
                DrawDesignDot(pick.screen,hot?5:chosen?4:2,new Color(color.r,color.g,color.b,hot||chosen?1:.55f));
                if(hot) DrawDesignDot(pick.screen,2,Color.white);
            }
            if(selectedMember!=null)
            {
                if(design.Frame.kind=="spaceframe")
                {
                    var t=design.Frame.tubes.FirstOrDefault(v=>v.id==selectedMember);
                    if(t!=null) DesignLine(ProjectPoint("n:"+t.a,rect),ProjectPoint("n:"+t.b,rect),menuBlue,3);
                }
                else
                {
                    var p=design.Frame.panels.FirstOrDefault(v=>v.id==selectedMember);
                    if(p!=null) { DesignLine(ProjectPoint("n:"+p.a,rect),ProjectPoint("n:"+p.b,rect),menuBlue,3); DesignLine(ProjectPoint("n:"+p.b,rect),ProjectPoint("n:"+p.c,rect),menuBlue,3); DesignLine(ProjectPoint("n:"+p.c,rect),ProjectPoint("n:"+p.a,rect),menuBlue,3); }
                }
            }
            for(int i=1;i<connection.Count;i++) DesignLine(ProjectPoint(connection[i-1],rect),ProjectPoint(connection[i],rect),menuBlue,2);
            if(connection.Count>0 && rect.Contains(mouse))
                DesignLine(ProjectPoint(connection[connection.Count-1],rect),hoverPoint!=null?ProjectPoint(hoverPoint,rect):mouse,menuBlue,2);
            if(hoverPoint!=null)
            {
                string label=hoverPoint.Substring(2); float w=Mathf.Min(rect.width-16,menuSmall.CalcSize(new GUIContent(label)).x+24);
                var tip=new Rect(Mathf.Clamp(mouse.x+14,rect.x+4,rect.xMax-w-4),Mathf.Clamp(mouse.y+18,rect.y+4,rect.yMax-50),w,42);
                MenuSurface(tip,menuSurface); Label(new Rect(tip.x+10,tip.y+6,w-20,32),label,menuSmall);
            }
            var e=Event.current;
            if(e.type==EventType.MouseDown && e.button==0 && rect.Contains(mouse))
            {
                GUI.FocusControl(null);
                if(!CommitDesignCell()) { e.Use(); return; }
                if(hoverPoint!=null)
                {
                    SetSelectedPoint(hoverPoint);
                    if(addNode) { nodeSource=hoverPoint; manualNode=false; }
                    else if(connectTool)
                    {
                        if(connection.Contains(hoverPoint)) connection.Clear();
                        else
                        {
                            connection.Add(hoverPoint);
                            int count=design.Frame.kind=="spaceframe"?2:3;
                            if(connection.Count==count)
                            {
                                DesignEdit(()=>design.Connect(connection,Number(diameterText))); connection.Clear();
                            }
                        }
                    }
                }
                else { selectedPoint=null; selectedMember=PickDesignMember(mouse,rect); connection.Clear(); }
                e.Use();
            }
        }
        void AddDesignPick(string key,Vector3 position,Rect rect)
        {
            var screen=designPreview.Project(position,rect);
            if(screen.z>0 && rect.Contains(screen)) designPicks.Add(new DesignPick {key=key,screen=screen,depth=screen.z});
        }
        Vector2 ProjectPoint(string key,Rect rect) => designPreview.Project(design.Point(key),rect);
        void DrawDesignDot(Vector2 point,float radius,Color color)
        { var old=GUI.color; GUI.color=color; GUI.DrawTexture(new Rect(point.x-radius,point.y-radius,radius*2,radius*2),nodeDot); GUI.color=old; }
        void DesignLine(Vector2 a,Vector2 b,Color color,float thickness)
        {
            var matrix=GUI.matrix; var old=GUI.color;
            GUI.color=color; GUIUtility.RotateAroundPivot(Mathf.Atan2(b.y-a.y,b.x-a.x)*Mathf.Rad2Deg,a);
            GUI.DrawTexture(new Rect(a.x,a.y-thickness*.5f,Vector2.Distance(a,b),thickness),Texture2D.whiteTexture);
            GUI.matrix=matrix; GUI.color=old;
        }
        string PickDesignMember(Vector2 mouse,Rect rect)
        {
            float best=8; string id=null;
            Action<string,string,string> edge=(member,a,b)=> {
                Vector2 p=ProjectPoint("n:"+a,rect),q=ProjectPoint("n:"+b,rect),v=q-p;
                float t=v.sqrMagnitude>0?Mathf.Clamp01(Vector2.Dot(mouse-p,v)/v.sqrMagnitude):0;
                float distance=Vector2.Distance(mouse,p+t*v);
                if(distance<best) { best=distance; id=member; }
            };
            if(design.Frame.kind=="spaceframe") foreach(var tube in design.Frame.tubes) edge(tube.id,tube.a,tube.b);
            else foreach(var panel in design.Frame.panels) { edge(panel.id,panel.a,panel.b); edge(panel.id,panel.b,panel.c); edge(panel.id,panel.c,panel.a); }
            return id;
        }
        void DisposeDesign()
        {
            designPreview?.Dispose(); designPreview=null;
            if(nodeDot!=null) Destroy(nodeDot);nodeDot=null;
        }
    }
}
