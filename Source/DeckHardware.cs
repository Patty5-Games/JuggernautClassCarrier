using System;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Patty5.CarrierCatapultLab {
    // Original temporary, non-colliding game visuals, mounted on the installed carrier instance.
    internal sealed class DeckHardware : IDisposable {
        private readonly Ship ship;
        private readonly GameObject root,shuttle;
        private readonly List<Material> materials=new List<Material>();
        private readonly List<ParticleSystem> vapour=new List<ParticleSystem>();
        private readonly Texture2D cloudTexture;
        private readonly Material dark,white,yellow,steel,green,amber,steam;
        private readonly BlastShield shield;
        private readonly Renderer readyLight;
        private readonly DeckArt art;
        private readonly bool detailed;
        private readonly int number;
        internal int Number=>number;
        internal bool DetailedArt=>detailed;
        private float shuttleAlong=15f;
        private readonly float trackLength;
        internal float TrackLength=>trackLength;
        private readonly float[] shuttleProfile;
        private readonly int layer;
        internal int ProbeFallbacks {get;private set;}
        internal bool Alive=>root&&ship;
        internal bool ShieldRaised=>shield==null||shield.Raised;
        internal bool HasShield=>shield!=null&&shield.Alive;
        internal string ShieldStatus=>!HasShield?"BLAST DEFLECTOR UNAVAILABLE":shield.Raised?"BLAST DEFLECTOR RAISED":shield.Stowed?"BLAST DEFLECTOR STOWED":"BLAST DEFLECTOR MOVING";
        internal static bool Probe(Ship ship,Vector3 estimate,Vector3 up,out Vector3 point){
            float best=float.PositiveInfinity;point=estimate;
            foreach(var hit in Physics.RaycastAll(estimate+up*7f,-up,14f,~0,QueryTriggerInteraction.Ignore)){
                var c=hit.collider;
                if(!c||Vector3.Dot(hit.normal,up)<.55f||(!c.transform.IsChildOf(ship.transform)&&c.GetComponentInParent<Ship>()!=ship&&(!ship.rb||c.attachedRigidbody!=ship.rb)))continue;
                // Ignore lower hull surfaces or overhead objects; the game's runway plane is the fallback.
                float offset=Vector3.Dot(hit.point-estimate,up);
                if(offset< -1.2f||offset>2f||hit.distance>=best)continue;
                best=hit.distance;point=hit.point;
            }
            return best<float.PositiveInfinity;
        }
        internal DeckHardware(Ship ship,Vector3 start,Vector3 forward,float length,float runwayWidth,bool detailedArt=true,int laneNumber=1){
            this.ship=ship;number=laneNumber;detailed=detailedArt;trackLength=Mathf.Max(35f,length-6f);
            layer=ship.gameObject.layer;
            foreach(var r in ship.GetComponentsInChildren<Renderer>(true))if(r.name.IndexOf("deck",StringComparison.OrdinalIgnoreCase)>=0){layer=r.gameObject.layer;break;}
            root=new GameObject($"Patty5 CAT {number} flight deck hardware");root.layer=layer;
            root.transform.SetParent(ship.transform,true);root.transform.SetPositionAndRotation(start,Quaternion.LookRotation(forward,ship.transform.up));
            try{
            var shader=Shader.Find("Universal Render Pipeline/Unlit")??Shader.Find("Unlit/Color")??Shader.Find("Sprites/Default")??Shader.Find("Standard");
            if(!shader)throw new InvalidOperationException("No visible deck marking shader found");
            if(detailed){
                art=new DeckArt(root.transform,Height,layer);
                dark=art.DarkMetal;white=art.WhitePaint;yellow=art.YellowPaint;steel=art.Rail;green=art.Green;amber=art.Amber;
                BuildDetailed(runwayWidth,length);
            }else{
            dark=Material(shader,new Color(.035f,.047f,.055f));white=Material(shader,new Color(.94f,.96f,.92f));yellow=Material(shader,new Color(1f,.75f,.055f));
            steel=Material(shader,new Color(.34f,.40f,.46f));green=Material(shader,new Color(.07f,1f,.22f));amber=Material(shader,new Color(1f,.37f,.025f));
            // Continuous twin rail and painted alignment marks, sampled on live carrier surface.
            for(float z=0;z<trackLength;z+=4f){
                float n=Mathf.Min(4f,trackLength-z),mid=z+n*.5f;
                DeckPart("Dark catapult slot",0,mid,.20f,.045f,n,dark,.035f);
                DeckPart("Steel guide rail",-.24f,mid,.10f,.05f,n,steel,.04f);
                DeckPart("Steel guide rail", .24f,mid,.10f,.05f,n,steel,.04f);
                if(((int)(z/4f))%2==0){DeckPart("White lane boundary",-2.75f,mid,.24f,.04f,n*.65f,white,.045f);DeckPart("White lane boundary",2.75f,mid,.24f,.04f,n*.65f,white,.045f);}
            }
            // The yellow box covers exactly the launch entry window; the center hash is the taxi target.
            float entryStart=CatapultRules.EntryStart,entryEnd=CatapultRules.EntryEnd(length),entryLength=entryEnd-entryStart,half=CatapultRules.EntryHalfWidth(runwayWidth);
            DeckPart("Yellow entry edge",-half,(entryEnd+entryStart)*.5f,.33f,.045f,entryLength,yellow,.05f);
            DeckPart("Yellow entry edge",half,(entryEnd+entryStart)*.5f,.33f,.045f,entryLength,yellow,.05f);
            DeckPart("Yellow entry threshold",0,entryStart,half*2+.3f,.045f,.50f,yellow,.055f);
            DeckPart("Yellow entry limit",0,entryEnd,half*2+.3f,.045f,.50f,yellow,.055f);
            DeckPart("Nose alignment mark",0,15f,7f,.055f,.50f,white,.07f);
            for(float z=6;z<trackLength-5;z+=20f){
                Segment("Launch arrow",-1.8f,z-2,0,z+.4f,.25f,white);
                Segment("Launch arrow",1.8f,z-2,0,z+.4f,.25f,white);
            }
            // Giant painted CAT 1 on both sides of the rail, legible from overhead and a taxiing cockpit.
            Letters(number==1?-6.1f:-3.6f,3.4f);Letters(number==1?6.1f:3.6f,3.4f);
            DeckPart("Deflector warning stripe",0,-5.0f,10.8f,.06f,.45f,yellow,.06f);
            for(int i=0;i<12;i++)DeckPart("Deflector hazard marking",(i-5.5f)*.9f,-5.0f,.38f,.065f,.50f,dark,.07f);
            }
            Vector3 shieldPoint=SurfaceWorld(0,-5.6f);
            shield=BlastShield.TryMake(ship,shieldPoint,forward,10f,true,layer,art,number);
            shuttle=new GameObject("Moving catapult shuttle");shuttle.layer=layer;shuttle.transform.SetParent(root.transform,false);
            if(detailed){
                art.Part(shuttle.transform,"Low profile shuttle body",new Vector3(0,.043f,0),new Vector3(.56f,.086f,.95f),art.Metal,cast:false);
                art.Part(shuttle.transform,"Machined shuttle head",new Vector3(0,.088f,.06f),new Vector3(.42f,.038f,.36f),art.Rail,cast:false);
                art.Part(shuttle.transform,"Launch bar receiver",new Vector3(0,.104f,.09f),new Vector3(.20f,.020f,.16f),art.Slot,cast:false);
                art.Part(shuttle.transform,"Worn caution band",new Vector3(0,.095f,-.34f),new Vector3(.52f,.023f,.13f),art.YellowPaint,cast:false);
                var lamp=art.Part(root.transform,"Inset lamp housing",new Vector3(3.9f,Height(3.9f,15f)+.025f,15f),new Vector3(.40f,.05f,.55f),art.DarkMetal,cast:false);
                var lens=art.Part(root.transform,$"Recessed CAT {number} status lens",new Vector3(3.9f,Height(3.9f,15f)+.06f,15f),new Vector3(.26f,.035f,.39f),art.Amber,cast:false);
                readyLight=lens.GetComponent<Renderer>();
            }else{
            Part(shuttle.transform,"Shuttle sled",new Vector3(0,.14f,0),new Vector3(1.22f,.22f,.87f),steel);
            Part(shuttle.transform,"Yellow launch bar",new Vector3(0,.26f,.05f),new Vector3(1.58f,.16f,.22f),yellow);
            Part(shuttle.transform,"Recessed center",new Vector3(0,.26f,-.2f),new Vector3(.42f,.10f,.48f),dark);
            var beacon=DeckPart($"CAT {number} ready status light",3.9f,15f,.65f,.22f,.65f,amber,.18f);
            readyLight=beacon.GetComponent<Renderer>();
            }
            var particleShader=Shader.Find("Sprites/Default")??Shader.Find("Universal Render Pipeline/Particles/Unlit")??shader;
            steam=Material(particleShader,Color.white);
            cloudTexture=new Texture2D(48,48,TextureFormat.RGBA32,false);cloudTexture.name="Patty5 soft steam";
            for(int y=0;y<48;y++)for(int x=0;x<48;x++){
                float radius=new Vector2((x-23.5f)/23.5f,(y-23.5f)/23.5f).magnitude;
                float noise=.89f+.11f*Mathf.Sin(x*.43f+y*.31f)*Mathf.Cos(y*.35f-x*.17f);
                float alpha=Mathf.Clamp01(1-radius)*noise;alpha=alpha*alpha*(3-2*alpha);cloudTexture.SetPixel(x,y,new Color(1,1,1,alpha));
            }
            cloudTexture.Apply();steam.mainTexture=cloudTexture;
            MakeVapour(detailed?-.41f:-1.15f);MakeVapour(detailed?.41f:1.15f);
            shuttleProfile=new float[Mathf.CeilToInt(trackLength/2f)+1];
            for(int i=0;i<shuttleProfile.Length;i++)shuttleProfile[i]=Height(0,Mathf.Min(trackLength,i*2f));
            PositionShuttle(shuttleAlong);
            }catch{Dispose();throw;}
        }
        private void BuildDetailed(float runwayWidth,float length){
            // Narrow non-skid inset band preserves the native carrier deck and existing runway markings.
            art.Strip(art.Grit,0,1.65f,0,trackLength,.012f);
            art.Strip(art.DarkMetal,0,.74f,0,trackLength,.018f);
            art.Strip(art.Slot,0,.16f,0,trackLength,.026f);
            art.Strip(art.Rail,-.22f,.13f,0,trackLength,.024f,.65f);
            art.Strip(art.Rail,.22f,.13f,0,trackLength,.024f,.65f);
            art.Strip(art.WhitePaint,-.89f,.14f,0,trackLength,.026f);
            art.Strip(art.WhitePaint,.89f,.14f,0,trackLength,.026f);
            // Fine cross-joints and fastening detail, entirely visual.
            for(float z=2;z<trackLength-1;z+=3.4f){
                art.Rect(art.DarkMetal,0,z,.70f,.028f,.028f);
                for(int side=-1;side<=1;side+=2){
                    art.Rect(art.Slot,side*.36f,z+.12f,.064f,.064f,.031f);
                    art.Rect(art.Rail,side*.36f,z+.12f,.035f,.035f,.033f);
                }
            }
            for(float z=8;z<trackLength-3;z+=8f){
                foreach(float x in new[]{-1.38f,1.38f}){
                    art.Rect(art.DarkMetal,x,z,.17f,.17f,.022f);
                    art.Rect(art.Rail,x,z,.105f,.035f,.026f);
                    art.Rect(art.Rail,x,z,.035f,.105f,.027f);
                }
                // Faded scuffs close to the rail rather than a full-deck recolor.
                art.Rect(art.Scuff,-.65f,z, .43f,5.5f,.024f,1,true);
                art.Rect(art.Scuff,.65f,z+1,.43f,5.5f,.024f,1,true);
                art.Rect(art.Scuff,-2.15f,z+.8f,.38f,7.2f,.022f,1,true);
                art.Rect(art.Scuff,2.15f,z+1.6f,.38f,7.2f,.022f,1,true);
            }
            float a=CatapultRules.EntryStart,b=CatapultRules.EntryEnd(length),half=CatapultRules.EntryHalfWidth(runwayWidth);
            art.Strip(art.YellowPaint,-half,.18f,a,b,.026f);
            art.Strip(art.YellowPaint,half,.18f,a,b,.026f);
            art.Rect(art.YellowPaint,0,a,half*2+.18f,.20f,.027f);
            art.Rect(art.YellowPaint,0,b,half*2+.18f,.20f,.027f);
            // Taxi/launch target hash remains clear and readable.
            art.Rect(art.WhitePaint,-1.9f,15f,2.0f,.22f,.027f);
            art.Rect(art.WhitePaint,1.9f,15f,2.0f,.22f,.027f);
            for(float z=30;z<trackLength-5;z+=9f){
                art.Rect(art.WhitePaint,-2.75f,z,.19f,4.3f,.027f);
                art.Rect(art.WhitePaint,2.75f,z,.19f,4.3f,.027f);
            }
            for(float z=35;z<trackLength-7;z+=28f){
                art.Line(art.WhitePaint,-1.7f,z-1.1f,-1.35f,z,.15f,.027f);
                art.Line(art.WhitePaint,-1.35f,z,-1.0f,z-1.1f,.15f,.027f);
                art.Line(art.WhitePaint,1.7f,z-1.1f,1.35f,z,.15f,.027f);
                art.Line(art.WhitePaint,1.35f,z,1.0f,z-1.1f,.15f,.027f);
            }
            art.Label("CAT "+number,-3.2f,7.4f,.52f,art.WhitePaint);
            art.Label("CAT "+number,3.2f,7.4f,.52f,art.WhitePaint);
            if(number==1)art.Label("JUGGERNAUT",-3.3f,1.6f,.36f,art.WhitePaint);
            // Deflector surround and heat staining, aligned to the original tested hinge position.
            art.Rect(art.DarkMetal,0,-7.15f,10.18f,3.38f,.015f);
            art.Rect(art.Heat,-2.05f,-1.3f,3.0f,5.1f,.021f,1,true);
            art.Rect(art.Heat,2.05f,-1.3f,3.0f,5.1f,.021f,1,true);
            for(int i=0;i<19;i++){
                float x=(i-9)*.54f;
                art.Rect(i%2==0?art.YellowPaint:art.DarkMetal,x,-5.29f,.53f,.26f,.028f);
            }
            art.Rect(art.YellowPaint,-5.18f,-7.0f,.12f,3.25f,.026f);
            art.Rect(art.YellowPaint,5.18f,-7.0f,.12f,3.25f,.026f);
            art.Rect(art.YellowPaint,0,-8.88f,10.46f,.12f,.026f);
            art.Rect(art.WhitePaint,0,trackLength-.14f,1.96f,.20f,.027f);
            art.Build();
        }
        private Material Material(Shader shader,Color color){var m=new Material(shader);m.color=color;materials.Add(m);return m;}
        private Vector3 SurfaceWorld(float x,float z){
            var estimate=root.transform.TransformPoint(new Vector3(x,0,z));
            if(Probe(ship,estimate,root.transform.up,out var hit))return hit;
            ProbeFallbacks++;return estimate;
        }
        private float Height(float x,float z)=>root.transform.InverseTransformPoint(SurfaceWorld(x,z)).y;
        private GameObject DeckPart(string label,float x,float z,float width,float height,float length,Material mat,float lift){
            return Part(root.transform,label,new Vector3(x,Height(x,z)+lift+height*.5f,z),new Vector3(width,height,length),mat);
        }
        private GameObject Part(Transform parent,string name,Vector3 local,Vector3 size,Material mat){
            var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.name=name;go.layer=layer;
            go.transform.SetParent(parent,false);go.transform.localPosition=local;go.transform.localScale=size;
            var c=go.GetComponent<Collider>();if(c){c.enabled=false;Object.Destroy(c);}
            var r=go.GetComponent<Renderer>();r.sharedMaterial=mat;r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;r.receiveShadows=false;
            return go;
        }
        private void Segment(string name,float x1,float z1,float x2,float z2,float width,Material mat){
            float x=(x1+x2)*.5f,z=(z1+z2)*.5f;
            var go=DeckPart(name,x,z,width,.05f,new Vector2(x2-x1,z2-z1).magnitude,mat,.065f);
            go.transform.localRotation=Quaternion.Euler(0,Mathf.Atan2(x2-x1,z2-z1)*Mathf.Rad2Deg,0);
        }
        private void Letters(float x,float z){
            // Stroke lettering is made from original game-world marking geometry, no font asset required.
            float s=1.2f,w=.19f;
            void L(float a,float b,float c,float d)=>Segment($"CAT {number} deck marking",x+a*s,z+b*s,x+c*s,z+d*s,w,yellow);
            L(-.62f,0,.62f,0);L(-.62f,0,-.62f,1.4f);L(-.62f,1.4f,.62f,1.4f);
            z+=2.2f;L(-.62f,0,0,1.4f);L(0,1.4f,.62f,0);L(-.42f,.48f,.42f,.48f);
            z+=2.2f;L(-.65f,1.4f,.65f,1.4f);L(0,1.4f,0,0);
            z+=2.2f;if(number==1){L(0,0,0,1.4f);L(-.42f,1.05f,0,1.4f);L(-.42f,0,.42f,0);}else{L(-.62f,1.4f,.62f,1.4f);L(.62f,1.4f,.62f,.75f);L(.62f,.75f,-.62f,0);L(-.62f,0,.62f,0);}
        }
        private void MakeVapour(float x){
            var go=new GameObject("Deck steam vent");go.layer=layer;go.transform.SetParent(shuttle.transform,false);go.transform.localPosition=new Vector3(x,.10f,0);go.transform.localRotation=Quaternion.Euler(-90,0,0);
            var p=go.AddComponent<ParticleSystem>();p.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=p.main;main.loop=true;main.startLifetime=new ParticleSystem.MinMaxCurve(.85f,1.8f);main.startSpeed=new ParticleSystem.MinMaxCurve(.7f,2.2f);main.startSize=new ParticleSystem.MinMaxCurve(.5f,1.4f);main.maxParticles=300;
            main.startColor=new ParticleSystem.MinMaxGradient(new Color(.96f,.98f,1f,.48f),new Color(1,1,1,.78f));
            main.simulationSpace=ParticleSystemSimulationSpace.Custom;main.customSimulationSpace=root.transform;
            var shape=p.shape;shape.enabled=true;shape.shapeType=ParticleSystemShapeType.Cone;shape.angle=30;shape.radius=.18f;
            var emission=p.emission;emission.enabled=true;emission.rateOverTime=5;
            var gradient=new Gradient();gradient.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(new Color(.88f,.93f,.97f),1)},new[]{new GradientAlphaKey(.1f,0),new GradientAlphaKey(.85f,.15f),new GradientAlphaKey(.55f,.50f),new GradientAlphaKey(0,1)});
            var color=p.colorOverLifetime;color.enabled=true;color.color=gradient;
            var size=p.sizeOverLifetime;size.enabled=true;size.size=new ParticleSystem.MinMaxCurve(1.5f,AnimationCurve.Linear(0,.6f,1,2.5f));
            var r=go.GetComponent<ParticleSystemRenderer>();r.sharedMaterial=steam;r.renderMode=ParticleSystemRenderMode.Billboard;
            p.Play();vapour.Add(p);
        }
        private void PositionShuttle(float along){
            float sample=Mathf.Clamp(along/2f,0,shuttleProfile.Length-1);int i=Mathf.FloorToInt(sample),j=Mathf.Min(i+1,shuttleProfile.Length-1);
            shuttle.transform.localPosition=new Vector3(0,Mathf.Lerp(shuttleProfile[i],shuttleProfile[j],sample-i)+(detailed?.019f:.07f),along);
        }
        internal void Tick(bool aligned,bool launching,bool raise,float noseAlong,bool ready,bool emitSteam){
            if(!Alive)return;
            if(shield!=null)shield.Step(raise);
            float desired=aligned||launching?Mathf.Clamp(noseAlong,0,trackLength):15f;
            shuttleAlong=launching?desired:Mathf.MoveTowards(shuttleAlong,desired,Time.deltaTime*35f);
            PositionShuttle(shuttleAlong);
            readyLight.sharedMaterial=ready||launching?green:amber;
            foreach(var p in vapour){if(!p)continue;var e=p.emission;e.rateOverTime=emitSteam?(launching?65f:aligned?12f:5f):0f;}
        }
        public void Dispose(){if(shield!=null)shield.Dispose();if(root)Object.Destroy(root);if(cloudTexture)Object.Destroy(cloudTexture);if(art!=null)art.Dispose();foreach(var m in materials)if(m)Object.Destroy(m);}
    }
}






