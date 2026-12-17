using System.Collections.Generic;
using UnityEngine;
using Clipper2Lib;

namespace BobDIL
{
    // Distances are from the painted boundary to the near face of a tire stack.
    public sealed class CoursePerimeter
    {
        public const float Clearance=.9144f,TireRadius=.337f;
        public sealed class Loop
        {
            public readonly Vector3[] points,outward;
            public Loop(Vector3[] points,Vector3[] outward){this.points=points;this.outward=outward;}
            public IEnumerable<(Vector3 position,Vector3 outward)> Samples(float spacing,float phase=0)
            {
                float length=0;
                for(int i=0;i<points.Length;i++)length+=Vector3.Distance(points[i],points[(i+1)%points.Length]);
                int count=Mathf.CeilToInt(length/spacing);float step=length/count,next=phase*step,travelled=0;
                int emitted=0;
                for(int i=0;i<points.Length && emitted<count;i++)
                {
                    int j=(i+1)%points.Length;float segment=Vector3.Distance(points[i],points[j]);
                    if(segment<.00001f)continue;
                    while(next<travelled+segment && emitted<count)
                    {
                        float t=(next-travelled)/segment;
                        yield return (Vector3.Lerp(points[i],points[j],t),Vector3.Lerp(outward[i],outward[j],t).normalized);
                        emitted++;next=(emitted+phase)*step;
                    }
                    travelled+=segment;
                }
            }
        }
        public readonly Loop[] loops;
        public readonly Vector3[] pavedLeft,pavedRight;
        readonly PathsD road;
        readonly float ground;
        public CoursePerimeter(Vector3[] left,Vector3[] right)
        {
            ground=left[0].y;
            // Union the actual corridor strips before expanding. Nearby lanes
            // share an apron when there is not enough space for separate walls.
            var strips=new PathsD();
            for(int i=0;i<left.Length;i++)
            {
                int j=(i+1)%left.Length;
                var path=new PathD{new PointD(left[i].x,left[i].z),new PointD(left[j].x,left[j].z),new PointD(right[j].x,right[j].z),new PointD(right[i].x,right[i].z)};
                if(Clipper.Area(path)<0)path.Reverse();strips.Add(path);
            }
            road=Clipper.Union(strips,FillRule.NonZero);
            loops=Expanded(Clearance+TireRadius);
            pavedLeft=Offset(left,right,Clearance+TireRadius).points;
            pavedRight=Offset(right,left,Clearance+TireRadius).points;
        }
        public Loop[] PlantLoops(int row)=>Expanded(Clearance+TireRadius+.95f+row*1.35f);
        Loop[] Expanded(float distance)
        {
            var paths=Clipper.InflatePaths(road,distance,JoinType.Round,EndType.Polygon,2,4,.003);
            var result=new List<Loop>();
            foreach(var path in paths)
            {
                if(path.Count<3)continue;
                var points=new Vector3[path.Count];var outward=new Vector3[path.Count];
                for(int i=0;i<path.Count;i++)points[i]=new Vector3((float)path[i].x,ground,(float)path[i].y);
                for(int i=0;i<points.Length;i++)
                {
                    Vector3 before=(points[i]-points[(i+points.Length-1)%points.Length]).normalized;
                    Vector3 after=(points[(i+1)%points.Length]-points[i]).normalized;
                    Vector3 tangent=before+after;
                    outward[i]=new Vector3(tangent.z,0,-tangent.x).normalized;
                }
                result.Add(new Loop(points,outward));
            }
            return result.ToArray();
        }
        public static Loop Offset(Vector3[] edge,Vector3[] opposite,float distance)
        {
            var points=new Vector3[edge.Length];var normals=new Vector3[edge.Length];
            for(int i=0;i<edge.Length;i++)
            {
                Vector3 before=(edge[i]-edge[(i+edge.Length-1)%edge.Length]).normalized;
                Vector3 after=(edge[(i+1)%edge.Length]-edge[i]).normalized;
                Vector3 a=new Vector3(before.z,0,-before.x),b=new Vector3(after.z,0,-after.x);
                Vector3 n=(a+b).normalized;
                if(Vector3.Dot(n,edge[i]-opposite[i])<0)n=-n;
                normals[i]=n;
                // Miter joins preserve perpendicular clearance on each segment.
                points[i]=edge[i]+n*(distance/Mathf.Max(.25f,Mathf.Abs(Vector3.Dot(n,a))));
            }
            return new Loop(points,normals);
        }
        public static Loop Rectangle(Bounds bounds)
        {
            Vector3 a=bounds.min,b=bounds.max;
            return new Loop(new[]{new Vector3(a.x,a.y,a.z),new Vector3(a.x,a.y,b.z),new Vector3(b.x,a.y,b.z),new Vector3(b.x,a.y,a.z)},
                new[]{new Vector3(-1,0,-1).normalized,new Vector3(-1,0,1).normalized,new Vector3(1,0,1).normalized,new Vector3(1,0,-1).normalized});
        }
        static bool Contains(Vector3[] polygon,Vector3 p)
        {
            bool inside=false;
            for(int i=0,j=polygon.Length-1;i<polygon.Length;j=i++)
            {
                Vector3 a=polygon[i],b=polygon[j];
                if((a.z>p.z)!=(b.z>p.z) && p.x<(b.x-a.x)*(p.z-a.z)/(b.z-a.z)+a.x)inside=!inside;
            }
            return inside;
        }
        public bool TryContact(Vector3 position,Vector3 extents,out TestLotEnvironment.Contact contact)
        {
            bool inside=false;foreach(var loop in loops)inside^=Contains(loop.points,position);
            float best=float.PositiveInfinity;Vector3 nearest=Vector3.zero,inward=Vector3.zero;
            foreach(var loop in loops)for(int i=0;i<loop.points.Length;i++)
            {
                int j=(i+1)%loop.points.Length;
                Vector3 a=loop.points[i],segment=loop.points[j]-a,delta=position-a;delta.y=0;
                float t=Mathf.Clamp01(Vector3.Dot(delta,segment)/Mathf.Max(.000001f,segment.sqrMagnitude));
                Vector3 point=a+segment*t;delta=position-point;delta.y=0;
                if(delta.sqrMagnitude>=best)continue;
                best=delta.sqrMagnitude;nearest=point;inward=-Vector3.Lerp(loop.outward[i],loop.outward[j],t).normalized;
            }
            float distance=Mathf.Sqrt(best);
            if(distance>.0001f){inward=position-nearest;inward.y=0;inward=inward.normalized*(inside?1:-1);}
            float clearance=TireRadius+Mathf.Abs(inward.x)*extents.x+Mathf.Abs(inward.z)*extents.z;
            Vector3 corrected=nearest+inward*clearance;corrected.y=position.y;
            contact=new TestLotEnvironment.Contact{position=corrected,point=nearest,normal=inward};
            return !inside || distance<clearance;
        }
    }
}
