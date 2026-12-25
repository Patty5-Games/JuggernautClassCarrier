using System;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;
namespace Patty5.CarrierCatapultLab {
    // Game-only virtual holdback. No physical joint, no parent change, no vertical force.
    // Every attached dynamic body receives the same deck-tangential velocity correction.
    internal sealed class DeckRestraint : IDisposable {
        private struct Pose {internal Rigidbody Body;internal Vector3 Position,Velocity,Angular,Center;internal Quaternion Rotation;internal int Depth;}
        private readonly Aircraft jet;
        private readonly Ship ship;
        private readonly List<Pose> poses=new List<Pose>();
        private readonly HashSet<Rigidbody> bodies=new HashSet<Rigidbody>();
        private readonly List<DeckContactDetector.WheelSample> wheels=new List<DeckContactDetector.WheelSample>();
        internal bool Alive=>jet&&ship&&jet.CockpitRB()&&!jet.CockpitRB().isKinematic;
        internal DeckRestraint(Aircraft aircraft,Ship carrier){jet=aircraft;ship=carrier;if(!Alive)throw new InvalidOperationException("No usable aircraft/carrier physics bodies");}
        private void Add(Rigidbody rb){if(rb&&rb!=ship.rb)bodies.Add(rb);}
        private void Gather(){
            bodies.Clear();Add(jet.rb);Add(jet.CockpitRB());
            if(jet.partLookup!=null)foreach(var part in jet.partLookup)if(part&&part.parentUnit==jet&&!part.IsDetached())Add(part.rb);
        }
        private Vector3 DeckVelocity(Vector3 point)=>ship.rb?ship.rb.GetPointVelocity(point):Vector3.zero;
        private static int Depth(Transform t){int n=0;while(t.parent){t=t.parent;n++;}return n;}
        private Vector3 TransformPoint(Vector3 point,Vector3 pivot,Quaternion yaw,Vector3 shift)=>pivot+yaw*(point-pivot)+shift;
        internal bool Align(DeckContactDetector detector,Vector3 start,Vector3 forward,Vector3 side,out string reason){
            reason="";if(!Alive){reason="AIRCRAFT PHYSICS UNAVAILABLE";return false;}
            var up=ship.transform.up;
            var heading=Vector3.ProjectOnPlane(jet.transform.forward,up);
            if(heading.sqrMagnitude<.5f){reason="INVALID AIRCRAFT HEADING";return false;}
            if(!detector.GetWheelSamples(jet,wheels,out var nose)){reason="NO NOSE WHEEL GEOMETRY";return false;}
            var yaw=Quaternion.AngleAxis(Vector3.SignedAngle(heading,forward,up),up);
            var pivot=jet.transform.position;
            var rotatedNose=TransformPoint(nose,pivot,yaw,Vector3.zero);
            float offset=Vector3.Dot(rotatedNose-start,side);
            var shift=-side*offset;
            if(shift.magnitude>8f){reason="MOVE CLOSER TO CAT 1";return false;}
            for(int i=1;i<=4;i++){float t=i*.25f;var partial=Quaternion.Slerp(Quaternion.identity,yaw,t);foreach(var w in wheels)if(!detector.ValidWheelDestination(ship,w,TransformPoint(w.Position,pivot,partial,shift*t))){reason="ALIGNMENT PATH NOT ON FLAT DECK";return false;}}
            // Conservative check for another aircraft at the target. No shove or teleport into parked aircraft.
            float size=Mathf.Max(4f,(jet.definition?.length??13f)*.35f);
            var end=pivot+shift;
            foreach(var other in Object.FindObjectsByType<Aircraft>(FindObjectsSortMode.None)){
                if(!other||other==jet||other.disabled)continue;
                float clearance=size+Mathf.Max(4f,(other.definition?.length??13f)*.35f);
                float t=shift.sqrMagnitude>.001f?Mathf.Clamp01(Vector3.Dot(other.transform.position-pivot,shift)/shift.sqrMagnitude):0f;
                if(Vector3.Distance(other.transform.position,Vector3.Lerp(pivot,end,t))<clearance){reason="CATAPULT ALIGNMENT AREA OCCUPIED";return false;}
            }
            Gather();poses.Clear();var cockpit=jet.CockpitRB();
            var commonPlanar=Vector3.ProjectOnPlane(cockpit.linearVelocity-DeckVelocity(cockpit.worldCenterOfMass),up);
            var shipAngular=ship.rb?ship.rb.angularVelocity:Vector3.zero;
            var commonYaw=up*Vector3.Dot(cockpit.angularVelocity-shipAngular,up);var cockpitCenter=cockpit.worldCenterOfMass;
            foreach(var body in bodies){
                poses.Add(new Pose{Body=body,Position=body.position,Rotation=body.rotation,Center=body.worldCenterOfMass,
                    Velocity=body.isKinematic?Vector3.zero:body.linearVelocity,Angular=body.isKinematic?Vector3.zero:body.angularVelocity,Depth=Depth(body.transform)});
            }
            // Apply one rigid transform to every connected airframe body, parents before children.
            // Preserve actual pitch, roll, height and gear geometry; only yaw and planar translation change.
            poses.Sort((a,b)=>a.Depth.CompareTo(b.Depth));
            foreach(var pose in poses){pose.Body.position=TransformPoint(pose.Position,pivot,yaw,shift);pose.Body.rotation=yaw*pose.Rotation;}
            foreach(var pose in poses){
                if(pose.Body.isKinematic)continue;
                var center=TransformPoint(pose.Center,pivot,yaw,shift);
                pose.Body.linearVelocity=DeckVelocity(center)+yaw*(pose.Velocity-DeckVelocity(pose.Center)-commonPlanar-Vector3.Cross(commonYaw,pose.Center-cockpitCenter));
                pose.Body.angularVelocity=shipAngular+yaw*(pose.Angular-shipAngular-commonYaw);
            }
            Physics.SyncTransforms();
            return true;
        }
        internal void ApplyPlanar(Vector3 delta){
            if(!Alive)return;
            // Double-project for numerical safety. There is no coupling to deck heave or pitch.
            delta=Vector3.ProjectOnPlane(delta,ship.transform.up);
            Gather();
            foreach(var body in bodies)if(!body.isKinematic)body.linearVelocity+=delta;
        }
        public void Dispose(){bodies.Clear();poses.Clear();wheels.Clear();}
    }
}

