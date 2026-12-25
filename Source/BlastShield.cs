using System;
using UnityEngine;
using Object=UnityEngine.Object;
namespace Patty5.CarrierCatapultLab {
    // Original procedural test visual: no copied mesh, physics collider or damage model.
    internal sealed class BlastShield : IDisposable {
        internal readonly Ship Ship;
        private readonly GameObject root;
        private readonly Transform hinge;
        private readonly Material plate,trim,hazard;
        private bool sharedMaterials; private float detailedWidth;
        private Transform[] cylinders,rods;
        private float angle;
        internal bool Alive=>root&&Ship;
        internal bool Raised=>Alive&&angle>=63f;
        internal bool Stowed=>angle<=.1f;
        private BlastShield(Ship ship,GameObject root,Transform hinge,Material plate,Material trim,Material hazard){this.Ship=ship;this.root=root;this.hinge=hinge;this.plate=plate;this.trim=trim;this.hazard=hazard;}
        private static bool Deck(Ship ship,Vector3 point,Vector3 up,out Vector3 deck){
            var hits=Physics.RaycastAll(point+up*12f,-up,24f,~0,QueryTriggerInteraction.Ignore);
            float best=float.PositiveInfinity;deck=Vector3.zero;
            foreach(var hit in hits){
                var c=hit.collider;
                if(!c||Vector3.Dot(hit.normal,up)<.8f||(!c.transform.IsChildOf(ship.transform)&&c.GetComponentInParent<Ship>()!=ship&&(!ship.rb||c.attachedRigidbody!=ship.rb)))continue;
                if(hit.distance<best){best=hit.distance;deck=hit.point;}
            }
            return best<float.PositiveInfinity;
        }
        internal static BlastShield TryMake(Ship ship,Vector3 estimate,Vector3 forward,float width,bool allowRunwayFallback=false,int layer=0,DeckArt art=null,int laneNumber=1){
            if(!ship)return null;
            var up=ship.transform.up; var right=Vector3.Cross(up,forward).normalized;
            width=Mathf.Clamp(width,5f,11f);
            bool middle=DeckHardware.Probe(ship,estimate,up,out var center),l=DeckHardware.Probe(ship,estimate-right*(width*.46f),up,out var left),r=DeckHardware.Probe(ship,estimate+right*(width*.46f),up,out var rightDeck);
            if(!middle||!l||!r||Mathf.Abs(Vector3.Dot(left-center,up))>.60f||Mathf.Abs(Vector3.Dot(rightDeck-center,up))>.60f){if(!allowRunwayFallback)return null;center=estimate;}
            if(art!=null)return Detailed(ship,center,forward,width,layer,art,laneNumber);
            var shader=Shader.Find("Universal Render Pipeline/Unlit")??Shader.Find("Unlit/Color")??Shader.Find("Universal Render Pipeline/Lit")??Shader.Find("Standard")??Shader.Find("Sprites/Default");
            if(!shader)return null;
            var plate=new Material(shader){color=new Color(.29f,.33f,.37f,1)};
            var trim=new Material(shader){color=new Color(.055f,.065f,.075f,1)};
            var hazard=new Material(shader){color=new Color(1f,.73f,.08f,1)};
            var root=new GameObject($"Patty5 CAT {laneNumber} jet blast deflector (visual only)");root.layer=layer;
            root.transform.SetParent(ship.transform,true);
            root.transform.SetPositionAndRotation(center+up*.07f,Quaternion.LookRotation(forward,up));
            var hinge=new GameObject("Shield hinge").transform;
            hinge.SetParent(root.transform,false);
            float each=width/3f;
            for(int i=0;i<3;i++){
                float x=(i-1)*each;
                Part("Deflector panel",hinge,new Vector3(x,.055f,-1.55f),new Vector3(each-.045f,.11f,3.1f),plate,layer);
                for(int rib=0;rib<3;rib++)Part("Panel reinforcement",hinge,new Vector3(x,.135f,-.4f-rib*1.1f),new Vector3(each-.09f,.055f,.12f),trim,layer);
                Part("Yellow panel edge",hinge,new Vector3(x,.15f,-2.99f),new Vector3(each-.08f,.05f,.19f),hazard,layer);
            }
            Part("Hinge casing",root.transform,new Vector3(0,.065f,0),new Vector3(width,.13f,.24f),hazard,layer);
            return new BlastShield(ship,root,hinge,plate,trim,hazard);
        }
        private static BlastShield Detailed(Ship ship,Vector3 center,Vector3 forward,float width,int layer,DeckArt art,int laneNumber){
            var root=new GameObject($"Patty5 CAT {laneNumber} flush naval jet blast deflector");root.layer=layer;
            root.transform.SetParent(ship.transform,true);
            root.transform.SetPositionAndRotation(center+ship.transform.up*.025f,Quaternion.LookRotation(forward,ship.transform.up));
            var hinge=new GameObject("Independent panel hinge").transform;hinge.SetParent(root.transform,false);
            var shield=new BlastShield(ship,root,hinge,art.Metal,art.DarkMetal,art.YellowPaint){sharedMaterials=true,detailedWidth=width,cylinders=new Transform[4],rods=new Transform[4]};
            try{
                const float depth=3.1f;
                float each=width/4f;
                for(int i=0;i<4;i++){
                    float x=(i-1.5f)*each;
                    // When stowed the upper face is nearly level with the native deck;
                    // thicker structure and ribs are on its underside, visible only when raised.
                    art.Part(hinge,"Deflector structural plate",new Vector3(x,-.075f,-depth*.5f),new Vector3(each-.055f,.15f,depth-.06f),art.Metal);
                    art.Part(hinge,"Inset heat-resistant face",new Vector3(x,.003f,-depth*.5f),new Vector3(each-.20f,.013f,depth-.26f),art.Grit,cast:false);
                    for(int r=0;r<7;r++){
                        float z=-.32f-r*.405f;
                        art.Part(hinge,"Weathered panel seam",new Vector3(x,.012f,z),new Vector3(each-.22f,.009f,.035f),art.DarkMetal,cast:false);
                        art.Part(hinge,"Panel edge fastener",new Vector3(x-each*.5f+.09f,.016f,z),new Vector3(.050f,.012f,.050f),art.Rail,cast:false);
                        art.Part(hinge,"Panel edge fastener",new Vector3(x+each*.5f-.09f,.016f,z),new Vector3(.050f,.012f,.050f),art.Rail,cast:false);
                    }
                    art.Part(hinge,"Stenciled caution edge",new Vector3(x,.012f,-depth+.105f),new Vector3(each-.12f,.016f,.115f),art.YellowPaint,cast:false);
                    for(int r=0;r<3;r++)art.Part(hinge,"Underside structural stiffener",new Vector3(x,-.19f,-.42f-r*1.05f),new Vector3(each-.20f,.17f,.13f),art.DarkMetal);
                    art.Part(hinge,"Under-panel reinforcing spine",new Vector3(x,-.20f,-depth*.5f),new Vector3(.14f,.18f,depth-.30f),art.DarkMetal);
                    art.Part(root.transform,"Flush hinge bearing",new Vector3(x,-.055f,0),new Vector3(each-.15f,.13f,.17f),art.Rail,cast:false);
                    art.Part(root.transform,"Actuator mounting foot",new Vector3(x,-.08f,-2.75f),new Vector3(.37f,.12f,.48f),art.DarkMetal,cast:false);
                    shield.cylinders[i]=art.Part(root.transform,"Deflector hydraulic body (visual)",Vector3.zero,Vector3.one,art.DarkMetal,PrimitiveType.Cylinder).transform;
                    shield.rods[i]=art.Part(root.transform,"Deflector polished piston (visual)",Vector3.zero,Vector3.one,art.Rail,PrimitiveType.Cylinder).transform;
                }
                shield.UpdateActuators(width);
                return shield;
            }catch{shield.Dispose();throw;}
        }
        private void UpdateActuators(float width){
            if(cylinders==null||rods==null)return;
            for(int i=0;i<cylinders.Length;i++){
                if(!cylinders[i]||!rods[i])continue;
                float x=(i-1.5f)*width/4f;
                Vector3 basePoint=new Vector3(x,-.13f,-2.75f);
                Vector3 attach=root.transform.InverseTransformPoint(hinge.TransformPoint(new Vector3(x,-.24f,-1.90f)));
                var mid=Vector3.Lerp(basePoint,attach,.58f);
                RodPose(cylinders[i],basePoint,mid,.19f);RodPose(rods[i],mid,attach,.105f);
            }
        }
        private static void RodPose(Transform t,Vector3 a,Vector3 b,float diameter){
            Vector3 d=b-a;t.localPosition=(a+b)*.5f;
            if(d.sqrMagnitude>.00001f)t.localRotation=Quaternion.FromToRotation(Vector3.up,d.normalized);
            t.localScale=new Vector3(diameter,d.magnitude*.5f,diameter);
        }
        private static void Part(string name,Transform parent,Vector3 local,Vector3 size,Material material,int layer){
            var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.name=name;go.layer=layer;
            go.transform.SetParent(parent,false);go.transform.localPosition=local;go.transform.localScale=size;
            var collider=go.GetComponent<Collider>();if(collider){collider.enabled=false;Object.Destroy(collider);}
            go.GetComponent<Renderer>().sharedMaterial=material;
        }
        internal void Step(bool raise){
            if(!Alive)return;
            angle=CatapultRules.ShieldAngle(angle,raise,Time.deltaTime);
            hinge.localRotation=Quaternion.Euler(angle,0,0);
            if(sharedMaterials)UpdateActuators(detailedWidth);
        }
        public void Dispose(){if(root)Object.Destroy(root);if(!sharedMaterials){if(plate)Object.Destroy(plate);if(trim)Object.Destroy(trim);if(hazard)Object.Destroy(hazard);}}
    }
}


