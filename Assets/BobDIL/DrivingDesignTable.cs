using System;
using System.Linq;
using UnityEngine;

namespace BobDIL
{
    public sealed partial class DrivingHud
    {
        int sheetRow=-1,sheetColumn;
        bool cellEditing;
        string cellText="";
        Vector2 sheetScroll;
        readonly float[] sheetWidths={190,270,95,95,95};
        void RestoreDesignHistory(bool redo)
        {
            DesignEdit(()=> {
                cellEditing=false; GUI.FocusControl(null);
                if(redo) design.Redo(); else design.Undo();
                finishHex=null;
                connection.Clear(); selectedMember=null;
                sheetRow=Mathf.Min(sheetRow,design.Frame.nodes.Count);
                selectedPoint=sheetRow>=0 && sheetRow<design.Frame.nodes.Count?"n:"+design.Frame.nodes[sheetRow].id:null;
            });
        }
        void SelectSheetPoint(string key)
        {
            showDesignTable=true;
            int row=design.Frame.nodes.FindIndex(n=>"n:"+n.id==key);
            if(row>=0) { sheetRow=row; sheetColumn=0; cellEditing=false; sheetScroll.y=Mathf.Max(0,row*28-42); }
            else sheetRow=-1;
        }
        bool CommitDesignCell()
        {
            if(!cellEditing) return true;
            try
            {
                FrameDesignSheet.SetCell(design,sheetRow,sheetColumn,cellText);
                cellEditing=false; GUI.FocusControl(null); designMessage=null;
                selectedPoint="n:"+design.Frame.nodes[sheetRow].id; connection.Clear(); return true;
            }
            catch(Exception error) { designMessage=error.Message; return false; }
        }
        void SelectDesignCell(int row,int column,bool edit=false)
        {
            if(!CommitDesignCell()) return;
            sheetRow=Mathf.Clamp(row,0,design.Frame.nodes.Count); sheetColumn=Mathf.Clamp(column,0,4);
            if(sheetRow<design.Frame.nodes.Count) { selectedPoint="n:"+design.Frame.nodes[sheetRow].id; selectedMember=null; }
            else selectedPoint=null;
            cellText=sheetRow<design.Frame.nodes.Count?FrameDesignSheet.Row(design,sheetRow)[sheetColumn]:"";
            cellEditing=edit; GUI.FocusControl(null);
        }
        void PasteDesignCells()
        {
            if(sheetRow<0) { sheetRow=design.Frame.nodes.Count; sheetColumn=0; }
            // Paste replaces the selected cell, including an empty append cell.
            // Do not try to validate its unfinished text before replacing it.
            cellEditing=false; GUI.FocusControl(null);
            DesignEdit(()=> {
                FrameDesignSheet.Paste(design,sheetRow,sheetColumn,GUIUtility.systemCopyBuffer);
                selectedPoint="n:"+design.Frame.nodes[sheetRow].id; selectedMember=null; connection.Clear();
                designMessage="Pasted. Ctrl+Z to undo.";
            });
        }
        void AppendDesignRow()
        {
            if(!CommitDesignCell()) return;
            DesignEdit(()=> {
                design.AddNode(design.NextNodeId,null,Vector3.zero);
                sheetRow=design.Frame.nodes.Count-1; sheetColumn=2;
                selectedPoint="n:"+design.Frame.nodes[sheetRow].id; cellText="0"; cellEditing=true;
                sheetScroll.y=sheetRow*28; connection.Clear();
            });
        }
        void DrawDesignTable(Rect rect)
        {
            MenuSurface(rect,menuSurface);
            if(MenuAction(new Rect(rect.x+12,rect.y+7,100,30),"Nodes  ↓")) showDesignTable=false;
            float x=rect.xMax-294;
            if(MenuAction(new Rect(x,rect.y+7,82,30),"+ Row")) AppendDesignRow();
            if(MenuAction(new Rect(x+90,rect.y+7,82,30),"Paste")) PasteDesignCells();
            GUI.enabled=sheetRow>=0 && sheetRow<design.Frame.nodes.Count;
            if(MenuAction(new Rect(x+180,rect.y+7,100,30),"Copy row")) GUIUtility.systemCopyBuffer=FrameDesignSheet.CopyRow(design,sheetRow);
            GUI.enabled=true;
            Label(new Rect(rect.x+12,rect.y+40,rect.width-24,22),"Click a cell · Enter to edit · Paste TSV / CSV / Markdown · XYZ in metres",menuSmall);
            var area=new Rect(rect.x+10,rect.y+66,rect.width-20,rect.height-76);
            var content=new Rect(0,0,sheetWidths.Sum()+36,(design.Frame.nodes.Count+2)*28);
            sheetScroll=GUI.BeginScrollView(area,sheetScroll,content);
            x=36;
            for(int c=0;c<5;c++) { Fill(new Rect(x,0,sheetWidths[c],28),new Color(.11f,.14f,.19f)); Label(new Rect(x+8,4,sheetWidths[c]-8,24),FrameDesignSheet.Headers[c],menuSmall); x+=sheetWidths[c]; }
            int first=Mathf.Max(0,(int)(sheetScroll.y/28)-1),last=Mathf.Min(design.Frame.nodes.Count,first+Mathf.CeilToInt(area.height/28)+3);
            for(int row=first;row<=last;row++)
            {
                float y=(row+1)*28;
                string[] cells=row<design.Frame.nodes.Count?FrameDesignSheet.Row(design,row):new[] {"+","","","",""};
                Label(new Rect(0,y+4,32,24),(row+1).ToString(),menuSmall);
                x=36;
                for(int column=0;column<5;column++)
                {
                    var cell=new Rect(x,y,sheetWidths[column]-1,27); bool selected=row==sheetRow && column==sheetColumn;
                    Fill(cell,selected?new Color(.18f,.37f,.60f):row==sheetRow?new Color(.10f,.17f,.25f):new Color(.07f,.085f,.115f));
                    if(selected && cellEditing)
                    {
                        GUI.SetNextControlName("design-cell");
                        cellText=GUI.TextField(cell,cellText,designField);
                        GUI.FocusControl("design-cell");
                    }
                    else
                    {
                        var style=new GUIStyle(menuSmall) {alignment=TextAnchor.MiddleLeft,wordWrap=false,clipping=TextClipping.Clip,padding=new RectOffset(7,4,0,0)};
                        if(GUI.Button(cell,cells[column],style)) SelectDesignCell(row,column,selected);
                    }
                    x+=sheetWidths[column];
                }
            }
            GUI.EndScrollView();
        }
        bool HandleDesignTableKeys(Event e)
        {
            if(sheetRow<0) return false;
            string focus=GUI.GetNameOfFocusedControl();
            if(!string.IsNullOrEmpty(focus) && focus!="design-cell") return false;
            if((e.type==EventType.ValidateCommand || e.type==EventType.ExecuteCommand) && (e.commandName=="Paste"||e.commandName=="Copy"))
            {
                if(e.type==EventType.ExecuteCommand)
                {
                    if(e.commandName=="Paste") PasteDesignCells();
                    else if(sheetRow<design.Frame.nodes.Count) GUIUtility.systemCopyBuffer=FrameDesignSheet.Row(design,sheetRow)[sheetColumn];
                }
                e.Use(); return true;
            }
            if(e.type!=EventType.KeyDown) return false;
            if((e.control||e.command) && e.keyCode==KeyCode.V) { PasteDesignCells(); e.Use(); return true; }
            if((e.control||e.command) && e.keyCode==KeyCode.C && !cellEditing && sheetRow<design.Frame.nodes.Count)
            { GUIUtility.systemCopyBuffer=FrameDesignSheet.Row(design,sheetRow)[sheetColumn]; e.Use(); return true; }
            if(e.keyCode==KeyCode.Escape && cellEditing) { cellEditing=false; GUI.FocusControl(null); e.Use(); return true; }
            if(e.keyCode==KeyCode.Return || e.keyCode==KeyCode.KeypadEnter || e.keyCode==KeyCode.F2)
            {
                if(cellEditing) { if(CommitDesignCell()) SelectDesignCell(sheetRow+1,sheetColumn); }
                else SelectDesignCell(sheetRow,sheetColumn,true);
                e.Use(); return true;
            }
            if(e.keyCode==KeyCode.Tab)
            {
                if(CommitDesignCell())
                {
                    int next=sheetRow*5+sheetColumn+(e.shift?-1:1); next=Mathf.Max(0,next);
                    SelectDesignCell(next/5,next%5);
                }
                e.Use(); return true;
            }
            if(!cellEditing)
            {
                int row=sheetRow,col=sheetColumn;
                if(e.keyCode==KeyCode.UpArrow) row--; else if(e.keyCode==KeyCode.DownArrow) row++;
                else if(e.keyCode==KeyCode.LeftArrow) col--; else if(e.keyCode==KeyCode.RightArrow) col++;
                else if(!e.control&&!e.command&&!e.alt&&e.character>=' ')
                { SelectDesignCell(row,col,true); cellText=e.character.ToString(); e.Use(); return true; }
                else return false;
                SelectDesignCell(row,col); e.Use(); return true;
            }
            return false;
        }
    }
}
