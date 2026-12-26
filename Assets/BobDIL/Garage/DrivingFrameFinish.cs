using UnityEngine;

namespace BobDIL
{
    public sealed partial class DrivingHud
    {
        string finishHex;
        static readonly string[] finishColors={"#E7E9EC","#25282D","#2675C9","#123F2B","#AD242B","#F3B62F","#EB641E","#6D527F"};
        static readonly string[] finishNames={"White","Graphite","Blue","Racing green","Red","Yellow","Orange","Violet"};
        void DrawFrameFinish()
        {
            GUILayout.Space(18); GUILayout.Label("FRAME FINISH",menuSmall); GUILayout.Space(8);
            GUILayout.BeginHorizontal();
            if(DesignButton("Bare steel",design.Frame.finish!="powder_coat"))
                DesignEdit(()=>design.Edit(f=>f.finish="steel"));
            if(DesignButton("Powder coat",design.Frame.finish=="powder_coat"))
                DesignEdit(()=>design.Edit(f=>f.finish="powder_coat"));
            GUILayout.EndHorizontal();
            if(design.Frame.finish!="powder_coat") return;
            for(int row=0;row<2;row++)
            {
                GUILayout.BeginHorizontal();
                for(int col=0;col<4;col++)
                {
                    int index=row*4+col;
                    var r=GUILayoutUtility.GetRect(20,28,GUILayout.ExpandWidth(true));
                    ColorUtility.TryParseHtmlString(finishColors[index],out var color);
                    bool selected=string.Equals(design.Frame.powder_color,finishColors[index],System.StringComparison.OrdinalIgnoreCase);
                    Fill(r,selected?menuWhite:menuRule);
                    Fill(new Rect(r.x+2,r.y+2,r.width-4,r.height-4),color);
                    if(GUI.Button(r,new GUIContent("",finishNames[index]),GUIStyle.none))
                    { finishHex=finishColors[index]; DesignEdit(()=>design.Edit(f=>f.powder_color=finishHex)); }
                }
                GUILayout.EndHorizontal(); GUILayout.Space(5);
            }
            if(finishHex==null) finishHex=design.Frame.powder_color ?? "#2675C9";
            GUILayout.Space(4); GUILayout.Label("Custom color  #RRGGBB",menuSmall);
            finishHex=DesignText("finish-color",finishHex);
            if(DesignButton("Apply color")) DesignEdit(()=>design.Edit(f=>f.powder_color=finishHex.Trim().ToUpperInvariant()));
        }
    }
}
