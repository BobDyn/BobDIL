using UnityEngine;

namespace BobDIL
{
    public sealed partial class DrivingHud
    {
        Texture2D forceRing;
        GUIStyle forceHeading,forceValue,forceCaption;
        static readonly string[] cornerNames={"FL","FR","RL","RR"};
        static readonly Color guide=new Color(.26f,.31f,.38f),rim=new Color(.58f,.67f,.76f);
        static readonly Color nearLimit=new Color(1,.72f,.27f),overLimit=new Color(1,.38f,.29f);

        void ForceToggles()
        {
            var prefs=session.Settings;
            GUILayout.BeginHorizontal();
            bool torque=GUILayout.Toggle(!prefs.hideHandwheelTorque," Handwheel torque",GUILayout.Width(218));
            bool tires=GUILayout.Toggle(!prefs.hideTireUtilization," Tire utilization");
            GUILayout.EndHorizontal();
            if(torque==prefs.hideHandwheelTorque || tires==prefs.hideTireUtilization)
            {
                prefs.hideHandwheelTorque=!torque;
                prefs.hideTireUtilization=!tires;
                session.Keyboard.Save();
            }
        }

        void DrawForceInstruments(float width,float height)
        {
            if(Event.current.type!=EventType.Repaint || !session.ModelReady) return;
            var state=session.State;
            bool torque=state.hasHandwheelTorque && !session.Settings.hideHandwheelTorque;
            bool tires=state.hasTireUtilization && !session.Settings.hideTireUtilization;
            if(!torque && !tires) return;
            if(forceHeading==null)
            {
                forceHeading=new GUIStyle(text){fontSize=13,fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleLeft};
                forceValue=new GUIStyle(forceHeading){alignment=TextAnchor.MiddleRight};
                forceCaption=new GUIStyle(small){alignment=TextAnchor.MiddleLeft};
                forceCaption.normal.textColor=Color.white;
            }
            // Below the course map, clear of the center instruments at narrow aspect ratios.
            float x=width-218,y=218;
            float available=height-y-(width<840?151:36);
            float scaleDown=Mathf.Clamp01(available/((tires?248:0)+(torque?90:0)));
            if(scaleDown<=0) return;
            var saved=GUI.matrix;
            GUIUtility.ScaleAroundPivot(new Vector2(scaleDown,scaleDown),new Vector2(x+200,y));
            if(torque)
            {
                Panel(new Rect(x,y,200,80));
                float value=state.handwheelTorque;
                Label(new Rect(x+12,y+6,104,23),"HANDWHEEL",forceHeading);
                Label(new Rect(x+104,y+6,85,23),value.ToString("+0.0;-0.0;0.0")+" Nm",forceValue,accent);
                float span=Mathf.Clamp(value/20,-1,1)*86;
                Fill(new Rect(x+14,y+38,172,5),guide);
                Fill(new Rect(x+100+Mathf.Min(0,span),y+38,Mathf.Abs(span),5),Mathf.Abs(value)>20?nearLimit:accent);
                Fill(new Rect(x+99,y+34,2,13),Color.white);
                float degrees=state.handwheelAngle*Mathf.Rad2Deg;
                string side=Mathf.Abs(degrees)<.05f ? "" : degrees>0 ? " R" : " L";
                Label(new Rect(x+12,y+51,176,21),$"{Mathf.Abs(degrees):F1}°{side}   /   ±{session.Keyboard.HandwheelLimitRadians*Mathf.Rad2Deg:0.##}°",forceCaption);
                y+=90;
            }
            if(tires)
            {
                Panel(new Rect(x,y,200,248));
                Label(new Rect(x+12,y+5,175,22),"TIRE UTILIZATION",forceHeading);
                Fill(new Rect(x+13,y+30,174,1),guide);
                if(forceRing==null) CreateForceRing();
                for(int i=0;i<4;i++)
                    DrawCorner(state,i,new Vector2(x+54+92*(i%2),y+72+94*(i/2)));
                Label(new Rect(x+12,y+222,178,20),"Drive up   /   Brake down",small);
            }
            GUI.matrix=saved;
        }

        void DrawCorner(DrivingState state,int i,Vector2 center)
        {
            float peakX=state.tirePeakX[i],peakY=state.tirePeakY[i];
            bool loaded=state.tireFz[i]>.001f;
            bool valid=loaded && peakX>.001f && peakY>.001f;
            float use=0;
            Color color=muted;
            if(valid)
            {
                // Display car forward up and tire-local positive lateral force left.
                Vector2 demand=new Vector2(-state.tireFy[i],-state.tireFx[i]);
                use=new Vector2(demand.x/peakY,demand.y/peakX).magnitude;
                float pixels=29/Mathf.Max(peakX,peakY);
                var radii=new Vector2(peakY,peakX)*pixels;
                Fill(new Rect(center.x-32,center.y-.5f,64,1),guide);
                Fill(new Rect(center.x-.5f,center.y-32,1,64),guide);
                var old=GUI.color;
                GUI.color=rim;
                GUI.DrawTexture(new Rect(center-radii*1.05f,radii*2.1f),forceRing);
                GUI.color=old;
                color=use>=1?overLimit:use>=.85f?nearLimit:accent;
                Vector2 tip=Vector2.ClampMagnitude(demand*pixels,34);
                if(tip.sqrMagnitude>1)
                {
                    var saved=GUI.matrix;
                    GUIUtility.RotateAroundPivot(Mathf.Atan2(tip.y,tip.x)*Mathf.Rad2Deg,center);
                    Fill(new Rect(center.x,center.y-1,tip.magnitude,2),color);
                    GUI.matrix=saved;
                }
                Fill(new Rect(center.x+tip.x-3,center.y+tip.y-3,6,6),color);
            }
            Label(new Rect(center.x-34,center.y+32,27,22),cornerNames[i],forceCaption,muted);
            string value=valid?Mathf.RoundToInt(100*use)+"%":loaded?"N/A":"AIR";
            Label(new Rect(center.x-15,center.y+32,50,22),value,forceValue,color);
        }

        void CreateForceRing()
        {
            const int n=128;
            forceRing=new Texture2D(n,n,TextureFormat.RGBA32,true){name="Tire envelope",wrapMode=TextureWrapMode.Clamp};
            var pixels=new Color32[n*n];
            for(int j=0;j<n;j++) for(int i=0;i<n;i++)
            {
                float r=new Vector2(i+.5f-n/2,j+.5f-n/2).magnitude;
                float alpha=Mathf.Clamp01(1.8f-Mathf.Abs(r-n/2/1.05f));
                pixels[j*n+i]=new Color(1,1,1,alpha);
            }
            forceRing.SetPixels32(pixels);
            forceRing.Apply(true,true);
        }
    }
}
