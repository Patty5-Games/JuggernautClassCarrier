using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace Patty5.CarrierCatapultLab {
    // All geometry and textures are original, instance-local, and non-colliding.
    internal sealed class DeckArt : IDisposable {
        private readonly List<Material> materials=new List<Material>();
        private readonly List<Texture2D> textures=new List<Texture2D>();
        private readonly List<Mesh> meshes=new List<Mesh>();
        private readonly Dictionary<Material,Batch> batches=new Dictionary<Material,Batch>();
        private readonly Transform root;
        private readonly Func<float,float,float> surface;
        private readonly int layer;
        private readonly Shader lit,transparent;
        internal readonly Material Grit,Slot,Rail,Metal,DarkMetal,WhitePaint,YellowPaint,Heat,Scuff,Green,Amber;
        private sealed class Batch {
            internal readonly List<Vector3> v=new List<Vector3>();
            internal readonly List<Vector2> uv=new List<Vector2>();
            internal readonly List<int> indices=new List<int>();
        }
        internal DeckArt(Transform root,Func<float,float,float> height,int layer){
            this.root=root;surface=height;this.layer=layer;
            lit=First("Universal Render Pipeline/Lit","Standard","Universal Render Pipeline/Unlit","Unlit/Texture","Sprites/Default");
            transparent=First("Sprites/Default","Unlit/Transparent","Universal Render Pipeline/Particles/Unlit");
            if(!lit)throw new InvalidOperationException("No usable deck material shader");
            try{
                Grit=Surface("Non-skid charcoal",new Color(.35f,.36f,.36f),0,.18f,0);
                Slot=Surface("Dark recessed slot",new Color(.095f,.11f,.12f),.18f,.3f,1);
                Rail=Surface("Brushed catapult steel",new Color(.48f,.50f,.51f),.63f,.45f,1);
                Metal=Surface("Weathered naval plate",new Color(.34f,.37f,.39f),.28f,.31f,2);
                DarkMetal=Surface("Graphite steel and seams",new Color(.16f,.18f,.19f),.22f,.27f,2);
                WhitePaint=Surface("Worn white deck paint",new Color(.81f,.81f,.77f),0,.18f,3);
                YellowPaint=Surface("Muted flight-deck yellow",new Color(.77f,.57f,.17f),0,.19f,3);
                Green=Light("Ready lens",new Color(.16f,.82f,.30f));
                Amber=Light("Standby lens",new Color(.87f,.51f,.095f));
                if(transparent){
                    Heat=Decal("Exhaust soot",new Color(.08f,.065f,.055f),0);
                    Scuff=Decal("Rubber streaking",new Color(.065f,.075f,.077f),1);
                }
            }catch{Dispose();throw;}
        }
        private static Shader First(params string[] names){foreach(var n in names){var s=Shader.Find(n);if(s&&s.isSupported)return s;}return null;}
        private static uint Hash(int x,int y,int salt){unchecked{uint h=(uint)x*374761393u+(uint)y*668265263u+(uint)salt*2246822519u;h=(h^(h>>13))*1274126177u;return h^(h>>16);}}
        private static float Noise(int x,int y,int salt)=>(Hash(x,y,salt)&65535)/65535f;
        private static float WrapNoise(float x,float y,int cells,int salt){
            int ix=Mathf.FloorToInt(x),iy=Mathf.FloorToInt(y);
            float tx=x-ix,ty=y-iy;tx=tx*tx*(3-2*tx);ty=ty*ty*(3-2*ty);
            int a=(ix%cells+cells)%cells,b=(iy%cells+cells)%cells,c=(a+1)%cells,d=(b+1)%cells;
            return Mathf.Lerp(Mathf.Lerp(Noise(a,b,salt),Noise(c,b,salt),tx),Mathf.Lerp(Noise(a,d,salt),Noise(c,d,salt),tx),ty);
        }
        private Texture2D NewTexture(string name,int width,int height,bool repeat=true){
            var t=new Texture2D(width,height,TextureFormat.RGBA32,true);
            t.name="Patty5 "+name;t.wrapMode=repeat?TextureWrapMode.Repeat:TextureWrapMode.Clamp;
            t.filterMode=FilterMode.Trilinear;t.anisoLevel=8;textures.Add(t);return t;
        }
        private Material Create(string name,Shader s,Texture2D tex,float metallic,float smoothness){
            var m=new Material(s){name="Patty5 "+name,color=Color.white};materials.Add(m);
            if(tex){if(m.HasProperty("_BaseMap"))m.SetTexture("_BaseMap",tex);if(m.HasProperty("_MainTex"))m.SetTexture("_MainTex",tex);}
            if(m.HasProperty("_BaseColor"))m.SetColor("_BaseColor",Color.white);
            if(m.HasProperty("_Metallic"))m.SetFloat("_Metallic",metallic);
            if(m.HasProperty("_Smoothness"))m.SetFloat("_Smoothness",smoothness);
            if(m.HasProperty("_Glossiness"))m.SetFloat("_Glossiness",smoothness);
            return m;
        }
        private Material Surface(string name,Color baseColor,float metal,float smooth,int type){
            const int n=128;var t=NewTexture(name,n,n);var pixels=new Color32[n*n];
            for(int y=0;y<n;y++)for(int x=0;x<n;x++){
                float fine=Noise(x,y,type+9)-.5f, broad=WrapNoise(x*8f/n,y*8f/n,8,92+type)-.5f;
                float coarse=WrapNoise(x*3f/n,y*3f/n,3,24+type)-.5f;
                float grain;
                if(type==0)grain=fine*.14f+broad*.085f+coarse*.055f;
                else if(type==1)grain=(Noise(x,0,110)-.5f)*.055f+fine*.05f+broad*.045f;
                else if(type==2)grain=fine*.055f+broad*.11f+coarse*.075f;
                else grain=fine*.06f+broad*.10f+coarse*.05f-(Noise(x,y,91)>.94f?.13f:0);
                pixels[y*n+x]=new Color(Mathf.Clamp01(baseColor.r+grain),Mathf.Clamp01(baseColor.g+grain),Mathf.Clamp01(baseColor.b+grain),1);
            }
            t.SetPixels32(pixels);t.Apply(true,false);
            var m=Create(name,lit,t,metal,smooth);
            if(type<=2&&m.HasProperty("_BumpMap")){
                var bump=new Texture2D(n,n,TextureFormat.RGBA32,true,true){name="Patty5 "+name+" micro-normal",wrapMode=TextureWrapMode.Repeat,filterMode=FilterMode.Trilinear,anisoLevel=8};textures.Add(bump);
                float H(int a,int b)=>type==1?Noise((a+n)%n,0,79):Noise((a+n)%n,(b+n)%n,76+type);
                var normals=new Color32[n*n];float amount=type==0?.30f:type==1?.15f:.12f;
                for(int y=0;y<n;y++)for(int x=0;x<n;x++){
                    var v=new Vector3((H(x-1,y)-H(x+1,y))*amount,(H(x,y-1)-H(x,y+1))*amount,1).normalized;
                    normals[y*n+x]=new Color(v.x*.5f+.5f,v.y*.5f+.5f,v.z*.5f+.5f,1);
                }
                bump.SetPixels32(normals);bump.Apply(true,false);m.SetTexture("_BumpMap",bump);m.EnableKeyword("_NORMALMAP");
                if(m.HasProperty("_BumpScale"))m.SetFloat("_BumpScale",1f);
            }
            return m;
        }
        private Material Light(string name,Color c){
            var m=Create(name,lit,null,0,.42f);m.color=c;if(m.HasProperty("_BaseColor"))m.SetColor("_BaseColor",c);
            if(m.HasProperty("_EmissionColor")){m.EnableKeyword("_EMISSION");m.SetColor("_EmissionColor",c*.45f);}return m;
        }
        private Material Decal(string name,Color color,int type){
            const int n=128;var t=NewTexture(name,n,n,false);var px=new Color32[n*n];
            for(int y=0;y<n;y++)for(int x=0;x<n;x++){
                float u=(x+.5f)/n*2-1,v=(y+.5f)/n*2-1;
                float falloff=Mathf.Clamp01(1-u*u-v*v);float grain=WrapNoise(x*8f/n,y*8f/n,8,144+type)*.55f+Noise(x,y,122+type)*.45f;
                float alpha=falloff*falloff*(.24f+grain*.55f)*(type==0?.36f:.26f);
                if(type==1){float streak=.55f+.45f*Mathf.Sin(u*24f+Noise(x,0,55)*2);alpha*=streak;}
                px[y*n+x]=new Color(color.r,color.g,color.b,alpha);
            }t.SetPixels32(px);t.Apply(true,false);return Create(name,transparent,t,0,0);
        }
        private void Quad(Material mat,Vector2 a,Vector2 b,Vector2 c,Vector2 d,float lift,float tile,bool decal){
            if(!mat)return;if(!batches.TryGetValue(mat,out var group)){group=new Batch();batches.Add(mat,group);}
            int i=group.v.Count;
            foreach(var p in new[]{a,b,c,d})group.v.Add(new Vector3(p.x,surface(p.x,p.y)+lift+.015f,p.y));
            if(decal){group.uv.Add(new Vector2(0,0));group.uv.Add(new Vector2(0,1));group.uv.Add(new Vector2(1,1));group.uv.Add(new Vector2(1,0));}
            else foreach(var p in new[]{a,b,c,d})group.uv.Add(p/tile);
            group.indices.Add(i);group.indices.Add(i+1);group.indices.Add(i+2);group.indices.Add(i);group.indices.Add(i+2);group.indices.Add(i+3);
        }
        internal void Rect(Material mat,float x,float z,float w,float l,float lift,float tile=1.4f,bool decal=false){
            if(w<=0||l<=0)return;float x0=x-w/2,x1=x+w/2,z0=z-l/2,z1=z+l/2;
            Quad(mat,new Vector2(x0,z0),new Vector2(x0,z1),new Vector2(x1,z1),new Vector2(x1,z0),lift,tile,decal);
        }
        internal void Line(Material mat,float x1,float z1,float x2,float z2,float width,float lift){
            var a=new Vector2(x1,z1);var b=new Vector2(x2,z2);var d=b-a;if(d.sqrMagnitude<.001f)return;
            var n=new Vector2(d.y,-d.x).normalized*width*.5f;
            Quad(mat,a-n,b-n,b+n,a+n,lift,1.4f,false);
        }
        internal void Strip(Material mat,float x,float width,float z0,float z1,float lift,float tile=1.4f){
            for(float z=z0;z<z1;z+=4){float end=Mathf.Min(z+4,z1);Rect(mat,x,(z+end)*.5f,width,end-z,lift,tile);}
        }
        // Stencil lettering built from straight strokes. Coordinates are deck-local, top toward bow.
        private static readonly Dictionary<char,float[]> Glyphs=new Dictionary<char,float[]>{
            {'C',new[]{.8f,1f,0f,1f,0f,1f,0f,0f,0f,0f,.8f,0f}},
            {'A',new[]{0f,0f,.4f,1f,.4f,1f,.8f,0f,.15f,.42f,.65f,.42f}},
            {'T',new[]{0f,1f,.8f,1f,.4f,1f,.4f,0f}},
            {'1',new[]{.2f,.76f,.46f,1f,.46f,1f,.46f,0f,.1f,0f,.8f,0f}}, 
            {'2',new[]{0f,1f,.8f,1f,.8f,1f,.8f,.55f,.8f,.55f,0f,0f,0f,0f,.8f,0f}},
            {'J',new[]{0f,1f,.8f,1f,.7f,1f,.7f,0f,.7f,0f,0f,0f,0f,0f,0f,.25f}},
            {'U',new[]{0f,1f,0f,0f,0f,0f,.8f,0f,.8f,0f,.8f,1f}},
            {'G',new[]{0f,0f,0f,1f,0f,1f,.8f,1f,0f,0f,.8f,0f,.8f,0f,.8f,.48f,.8f,.48f,.4f,.48f}},
            {'E',new[]{0f,0f,0f,1f,0f,1f,.8f,1f,0f,.5f,.65f,.5f,0f,0f,.8f,0f}},
            {'R',new[]{0f,0f,0f,1f,0f,1f,.8f,1f,.8f,1f,.8f,.5f,.8f,.5f,0f,.5f,0f,.5f,.8f,0f}},
            {'N',new[]{0f,0f,0f,1f,0f,1f,.8f,0f,.8f,0f,.8f,1f}}
        };
        internal void Label(string value,float x,float z,float scale,Material paint){
            float advance=scale*1.03f;float origin=x-(value.Length*advance-scale*.23f)*.5f;
            for(int j=0;j<value.Length;j++){
                if(!Glyphs.TryGetValue(value[j],out var segments))continue;
                for(int i=0;i<segments.Length;i+=4)Line(paint,origin+j*advance+segments[i]*scale,z+segments[i+1]*scale,origin+j*advance+segments[i+2]*scale,z+segments[i+3]*scale,scale*.115f,.029f);
            }
        }
        internal void Build(){
            foreach(var entry in batches){
                var b=entry.Value;if(b.v.Count==0)continue;
                var mesh=new Mesh{name="Patty5 batched "+entry.Key.name};meshes.Add(mesh);
                if(b.v.Count>65535)mesh.indexFormat=IndexFormat.UInt32;
                mesh.SetVertices(b.v);mesh.SetUVs(0,b.uv);mesh.SetTriangles(b.indices,0);mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();
                var go=new GameObject(entry.Key.name+" surface");go.layer=layer;go.transform.SetParent(root,false);
                go.AddComponent<MeshFilter>().sharedMesh=mesh;var renderer=go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial=entry.Key;renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=true;
            }batches.Clear();
        }
        internal GameObject Part(Transform parent,string name,Vector3 pos,Vector3 scale,Material mat,PrimitiveType primitive=PrimitiveType.Cube,bool cast=true){
            var go=GameObject.CreatePrimitive(primitive);go.name=name;go.layer=layer;
            go.transform.SetParent(parent,false);go.transform.localPosition=pos;go.transform.localScale=scale;
            var collider=go.GetComponent<Collider>();if(collider){collider.enabled=false;Object.Destroy(collider);}
            var renderer=go.GetComponent<Renderer>();renderer.sharedMaterial=mat;renderer.shadowCastingMode=cast?ShadowCastingMode.On:ShadowCastingMode.Off;renderer.receiveShadows=true;
            return go;
        }
        public void Dispose(){foreach(var m in meshes)if(m)Object.Destroy(m);foreach(var m in materials)if(m)Object.Destroy(m);foreach(var t in textures)if(t)Object.Destroy(t);meshes.Clear();materials.Clear();textures.Clear();batches.Clear();}
    }
}



