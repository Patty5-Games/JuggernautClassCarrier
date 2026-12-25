using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Patty5.CarrierCatapultLab {
    // A game-only support detector. Geometry is measured at the actual landing gear, never from an aircraft altitude guess.
    internal sealed class DeckContactDetector {
        internal struct Support {
            internal int Known,Extended,Native,Probe,Total;
            internal float NoseAlong,ClosestGap;
        }
        private readonly FieldInfo owner=AccessTools.Field(typeof(LandingGear),"aircraft"),part=AccessTools.Field(typeof(LandingGear),"attachedPart"),
            wheels=AccessTools.Field(typeof(LandingGear),"wheels"),radius=AccessTools.Field(typeof(LandingGear),"wheelRadius"),
            castPoint=AccessTools.Field(typeof(LandingGear),"castPoint"),travel=AccessTools.Field(typeof(LandingGear),"suspensionTravel"),fold=AccessTools.Field(typeof(LandingGear),"foldAmount"),
            nativeHit=AccessTools.Field(typeof(LandingGear),"hit"),nativeCollider=AccessTools.Field(typeof(LandingGear),"contactCollider"),nativeCompression=AccessTools.Field(typeof(LandingGear),"compressionForce");
        private readonly HashSet<LandingGear> found=new HashSet<LandingGear>();
        private readonly RaycastHit[] hits=new RaycastHit[64];
        private Aircraft current;
        private float refreshAt;
        internal bool Available=>owner!=null&&part!=null&&wheels!=null&&radius!=null&&castPoint!=null&&travel!=null&&fold!=null;
        internal void Reset(){current=null;found.Clear();refreshAt=0;}
        private void Add(LandingGear g,Aircraft jet){
            if(!g)return;
            if(owner.GetValue(g) is Aircraft a&&a==jet)found.Add(g);
            else if(part.GetValue(g) is UnitPart p&&p&&p.parentUnit==jet)found.Add(g);
        }
        private void Refresh(Aircraft jet){
            current=jet;refreshAt=Time.unscaledTime+1.0f;found.Clear();
            foreach(var g in jet.GetComponentsInChildren<LandingGear>(true))Add(g,jet);
            // Complex physics can reparent landing gear with a separately simulated AeroPart.
            if(jet.partLookup!=null)foreach(var p in jet.partLookup)if(p&&!p.IsDetached())foreach(var g in p.GetComponentsInChildren<LandingGear>(true))Add(g,jet);
            foreach(var g in Object.FindObjectsByType<LandingGear>(FindObjectsInactive.Include,FindObjectsSortMode.None))Add(g,jet);
        }
        private static bool Owns(Ship ship,Collider c)=>c&&c.enabled&&!c.isTrigger&&(c.transform.IsChildOf(ship.transform)||c.GetComponentInParent<Ship>()==ship||(ship.rb&&c.attachedRigidbody==ship.rb));
        private bool Probe(Ship ship,Vector3 origin,Vector3 direction,float length,out float distance){
            distance=float.PositiveInfinity;
            if(length<=0||!CatapultRules.Finite(length))return false;
            int count=Physics.RaycastNonAlloc(origin,direction,hits,length,~0,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++){
                var h=hits[i];
                if(!Owns(ship,h.collider)||Vector3.Dot(h.normal,ship.transform.up)<.55f)continue;
                if(h.distance<distance)distance=h.distance;
            }
            return CatapultRules.Finite(distance);
        }
        internal struct WheelSample {internal Vector3 Position;internal float Radius;}
        internal bool GetWheelSamples(Aircraft jet,List<WheelSample> samples,out Vector3 nose){
            samples.Clear();nose=Vector3.zero;
            if(!Available||!jet)return false;
            if(current!=jet||Time.unscaledTime>=refreshAt)Refresh(jet);
            float leading=float.NegativeInfinity;var forward=jet.transform.forward;var origin=jet.transform.position;
            foreach(var g in found){
                if(!g||!(part.GetValue(g) is UnitPart p)||!p||p.IsDetached()||(p.parentUnit!=jet&&owner.GetValue(g) as Aircraft!=jet))continue;
                if(!(fold.GetValue(g) is float folding)||!CatapultRules.Finite(folding)||folding>.25f)continue;
                if(!(radius.GetValue(g) is float r)||!CatapultRules.Finite(r)||r<=.025f||r>=2.5f||!(wheels.GetValue(g) is Transform[] wheelList))continue;
                foreach(var w in wheelList){
                    if(!w||!w.gameObject.activeInHierarchy)continue;
                    samples.Add(new WheelSample{Position=w.position,Radius=r});
                    leading=Mathf.Max(leading,Vector3.Dot(w.position-origin,forward));
                }
            }
            if(samples.Count<2)return false;
            int n=0;
            foreach(var sample in samples)if(Vector3.Dot(sample.Position-origin,forward)>=leading-.6f){nose+=sample.Position;n++;}
            if(n==0)return false;nose/=n;return true;
        }
        internal bool ValidWheelDestination(Ship ship,WheelSample sample,Vector3 candidate){
            var up=ship.transform.up;
            const float lift=1.1f;
            if(!Probe(ship,sample.Position+up*lift,-up,lift+sample.Radius+.75f,out float oldGap))return false;
            if(!Probe(ship,candidate+up*lift,-up,lift+sample.Radius+.75f,out float newGap))return false;
            // Preserve the current suspension height. Never snap wheels through a step or over an edge.
            return Mathf.Abs(newGap-oldGap)<=.28f&&newGap-lift-sample.Radius>=-.7f&&newGap-lift-sample.Radius<=.55f;
        }
        internal Support Read(Aircraft jet,Ship ship,Vector3 start,Vector3 forward){
            var result=new Support{ClosestGap=float.PositiveInfinity,NoseAlong=float.NaN};
            if(!Available||!jet||!ship)return result;
            if(current!=jet||Time.unscaledTime>=refreshAt)Refresh(jet);
            result.Known=found.Count;
            var up=ship.transform.up;
            foreach(var g in found){
                if(!g||!(part.GetValue(g) is UnitPart p)||!p||p.IsDetached()||(p.parentUnit!=jet&&owner.GetValue(g) as Aircraft!=jet))continue;
                if(!(fold.GetValue(g) is float folding)||!CatapultRules.Finite(folding)||folding>.25f)continue;
                result.Extended++;
                var cast=castPoint.GetValue(g) as Transform;
                float length=travel.GetValue(g) is float t?t:0;
                float wheelRadius=radius.GetValue(g) is float r?r:0;
                bool geometric=false,native=false;
                // The real game wheel visual centers are valid even when a resting suspension reports zero force.
                if(wheels.GetValue(g) is Transform[] wheelList&&CatapultRules.Finite(wheelRadius)&&wheelRadius>.025f&&wheelRadius<2.5f){
                    foreach(var wheel in wheelList){
                        if(!wheel||!wheel.gameObject.activeInHierarchy)continue;
                        float along=Vector3.Dot(wheel.position-start,forward);
                        if(!CatapultRules.Finite(result.NoseAlong)||along>result.NoseAlong)result.NoseAlong=along;
                        const float lift=.65f;
                        if(Probe(ship,wheel.position+up*lift,-up,lift+wheelRadius+.48f,out float d)){
                            float gap=d-lift-wheelRadius;result.ClosestGap=Mathf.Min(result.ClosestGap,gap);
                            if(CatapultRules.WheelGapSupported(gap))geometric=true;
                        }
                    }
                }
                // Also repeat the game's own suspension linecast, allowing a small resting-contact tolerance.
                if(cast&&CatapultRules.Finite(length)&&length>.025f&&length<5f){
                    if(Probe(ship,cast.position,-cast.up,length+.40f,out float d)){
                        float gap=d-length;result.ClosestGap=Mathf.Min(result.ClosestGap,gap);
                        if(CatapultRules.SuspensionGapSupported(gap,length))geometric=true;
                    }
                    // Check the native collision sample against the current suspension geometry, never a stale collider alone.
                    if(g.isActiveAndEnabled&&nativeHit!=null&&nativeCollider!=null&&nativeCompression!=null&&nativeHit.GetValue(g) is RaycastHit hit&&
                       nativeCollider.GetValue(g) is Collider c&&hit.collider==c&&Owns(ship,c)&&Vector3.Dot(hit.normal,up)>.55f&&
                       nativeCompression.GetValue(g) is float force&&CatapultRules.Finite(force)&&force>=0&&
                       Vector3.Distance(cast.position,hit.point)<=length+.35f)native=true;
                }
                if(native)result.Native++;
                if(geometric)result.Probe++;
                if(native||geometric)result.Total++;
            }
            return result;
        }
    }
}

