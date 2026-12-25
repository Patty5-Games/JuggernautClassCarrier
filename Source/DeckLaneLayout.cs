using System;
using UnityEngine;

namespace Patty5.CarrierCatapultLab {
    // An original second, staggered launch lane, fitted only on the custom carrier.
    // Coordinates are game-local; no stock runway, mesh, or AI path is added or changed.
    internal sealed class DeckLaneLayout {
        internal readonly Vector3 LocalStart,LocalEnd;
        internal readonly float Width;
        internal DeckLaneLayout(Vector3 start,Vector3 end,float width){LocalStart=start;LocalEnd=end;Width=width;}
        private static bool Surface(Ship ship,Vector3 point,float deckY){
            var pos=ship.transform.TransformPoint(point);
            return DeckHardware.Probe(ship,pos,ship.transform.up,out var hit)&&Mathf.Abs(ship.transform.InverseTransformPoint(hit).y-deckY)<.38f;
        }
        private static bool ClearAbove(Ship ship,Vector3 point,Vector3 forward,float halfWidth){
            // Ship-owned solid objects only; aircraft traffic is separately checked before each launch.
            var pose=Quaternion.LookRotation(ship.transform.TransformDirection(forward),ship.transform.up);
            Vector3 center=ship.transform.TransformPoint(point)+ship.transform.up*3.15f;
            foreach(var collider in Physics.OverlapBox(center,new Vector3(halfWidth,2.2f,2.6f),pose,~0,QueryTriggerInteraction.Ignore)){
                if(!collider||!collider.enabled)continue;
                if(collider.transform.IsChildOf(ship.transform)||collider.GetComponentInParent<Ship>()==ship||(ship.rb&&collider.attachedRigidbody==ship.rb))return false;
            }
            return true;
        }
        private static bool Verify(Ship ship,Vector3 primaryStart,Vector3 primaryEnd,Vector3 start,Vector3 end,float deckY,out string error){
            error="";
            Vector3 dir=Vector3.ProjectOnPlane(end-start,Vector3.up);float length=dir.magnitude;
            if(length<110f){error="insufficient launch length";return false;}
            dir/=length;Vector3 side=Vector3.Cross(Vector3.up,dir).normalized;
            float track=length-6f,entryEnd=CatapultRules.EntryEnd(length);
            // Validate the usable lane, including both main-gear paths, the entry box and the deflector footprint.
            for(float z=-9f;z<=length-1f;z+=4f){
                float width=z<0||z<=entryEnd?5.15f:3.25f;
                for(int x=-1;x<=1;x++){
                    var p=start+dir*z+side*(x*width);
                    if(!Surface(ship,p,deckY)){error=$"deck support missing at local {p:F1}";return false;}
                }
                if(z>=0&&!ClearAbove(ship,start+dir*z,dir,z<=entryEnd?4.6f:3.5f)){error=$"ship structure in launch path at {z:F0}m";return false;}
                if(z>=0&&z<=track){
                    float f=Mathf.Clamp01((start.z+dir.z*z-primaryStart.z)/(primaryEnd.z-primaryStart.z));
                    var p=Vector3.Lerp(primaryStart,primaryEnd,f);
                    float separation=Mathf.Abs(Vector3.Dot(start+dir*z-p,Vector3.Cross(Vector3.up,(primaryEnd-primaryStart).normalized)));
                    if(separation<5.5f){error="rails converge too closely";return false;}
                }
            }
            // The final few metres need explicit samples; the earlier loop may stop before them.
            for(int x=-1;x<=1;x++)if(!Surface(ship,start+dir*(length-1)+side*(x*3.25f),deckY)){error="bow release surface missing";return false;}
            if(!ClearAbove(ship,start+dir*(length-4),dir,3.5f)){error="bow path obstructed";return false;}
            return true;
        }
        internal static DeckLaneLayout Fit(Ship ship,Vector3 primaryWorldStart,Vector3 primaryWorldEnd,out string result){
            result="";
            var a=ship.transform.InverseTransformPoint(primaryWorldStart);var b=ship.transform.InverseTransformPoint(primaryWorldEnd);
            if(!DeckHardware.Probe(ship,primaryWorldStart,ship.transform.up,out var hit)){result="primary deck height unavailable";return null;}
            float deckY=ship.transform.InverseTransformPoint(hit).y;
            if(b.z-a.z<100f){result="unexpected forward deck orientation";return null;}
            // The annotated CAT 2 box is forward of CAT 1 and to its starboard side.
            // Prefer the marked location, then try a bounded set of nearby fits on the actual deck.
            string first="";
            foreach(float z in new[]{8f,3f,13f,-2f,-7f})foreach(float x in new[]{5.2f,3.8f,6.6f,2.5f})foreach(float endX in new[]{7.1f,6.6f,7.8f}){
                var start=new Vector3(x,a.y,z);var end=new Vector3(endX,a.y,b.z);
                if(Verify(ship,a,b,start,end,deckY,out string error)){
                    result=$"start {start:F2}, end {end:F2}, length {(end-start).magnitude:F1}m; verified deck and clearance";
                    return new DeckLaneLayout(start,end,14.5f);
                }
                if(string.IsNullOrEmpty(first))first=error;
            }
            result="no safe fit near the annotated position; first candidate: "+first;
            return null;
        }
    }
}
