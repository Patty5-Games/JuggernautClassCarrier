using System;
using System.Collections.Generic;
using BepInEx.Logging;
using HarmonyLib;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace Patty5.CarrierCatapultLab {
    // Runtime-only edit of the user's installed carrier instance. Never exports or modifies stock game files.
    internal sealed class FlatDeckConversion : IDisposable {
        private sealed class MeshEdit {internal MeshFilter Filter;internal Mesh Original,Changed;internal MeshCollider Collider;}
        private sealed class ColliderEdit {internal Collider Original;internal GameObject Replacement;internal bool WasEnabled;}
        private readonly List<MeshEdit> meshes=new List<MeshEdit>();
        private readonly List<ColliderEdit> colliders=new List<ColliderEdit>();
        private readonly Ship ship;
        private readonly Airbase.Runway runway;
        private readonly Vector3 originalEnd;
        private readonly bool originalSki;
        private readonly float originalLength;
        private readonly ManualLogSource log;
        internal bool Alive=>ship;
        internal Airbase.Runway Runway=>runway;
        internal bool Success{get;private set;}
        private FlatDeckConversion(Ship s,Airbase.Runway r,ManualLogSource l){ship=s;runway=r;log=l;originalEnd=s.transform.InverseTransformPoint(r.End.position);originalSki=r.SkiJump;originalLength=r.Length;}
        private static Bounds TransformBounds(Transform frame,Transform owner,Bounds b){
            var p=frame.InverseTransformPoint(owner.TransformPoint(b.min));var result=new Bounds(p,Vector3.zero);
            for(int x=0;x<2;x++)for(int y=0;y<2;y++)for(int z=0;z<2;z++)result.Encapsulate(frame.InverseTransformPoint(owner.TransformPoint(new Vector3(x==0?b.min.x:b.max.x,y==0?b.min.y:b.max.y,z==0?b.min.z:b.max.z))));
            return result;
        }
        private Bounds ColliderFootprint(Collider c){
            if(c is BoxCollider box)return TransformBounds(ship.transform,box.transform,new Bounds(box.center,box.size));
            if(c is CapsuleCollider cap){var size=Vector3.one*cap.radius*2;size[cap.direction]=Mathf.Max(cap.height,cap.radius*2);return TransformBounds(ship.transform,cap.transform,new Bounds(cap.center,size));}
            return TransformBounds(ship.transform,c.transform,new Bounds(Vector3.zero,Vector3.one));
        }
        internal static FlatDeckConversion Apply(Ship ship,Airbase.Runway runway,ManualLogSource log){
            var result=new FlatDeckConversion(ship,runway,log);
            try{result.Convert();return result;}catch(Exception ex){log.LogError("FLAT DECK CONVERSION FAILED: "+ex);result.Dispose();return result;}
        }
        private static bool Structural(MeshFilter f){
            string name=(f.name+" "+f.sharedMesh.name).ToLowerInvariant();
            return name.Contains("deck")||name.Contains("hull")||name.Contains("bow")||name.Contains("ski")||name.Contains("ramp")||name.Contains("carrier")||name.Contains("marking")||name.Contains("decal")||name.Contains("paint");
        }
        private void Convert(){
            if(!ship||!runway.Start||!runway.End)throw new InvalidOperationException("Carrier runway not present");
            var ramp=new List<Collider>();Bounds region=new Bounds();
            foreach(var c in ship.GetComponentsInChildren<Collider>(true)){
                if(!c||!c.enabled||!c.name.StartsWith("rampCollider",StringComparison.OrdinalIgnoreCase)||(!(c is BoxCollider)&&!(c is CapsuleCollider)))continue;
                var b=ColliderFootprint(c);if(ramp.Count==0)region=b;else region.Encapsulate(b);ramp.Add(c);
            }
            if(ramp.Count==0)throw new InvalidOperationException("No stock ramp colliders located; refusing an unverified conversion");
            if(!DeckHardware.Probe(ship,runway.Start.position,ship.transform.up,out var surface))throw new InvalidOperationException("Could not verify original flat deck height");
            float top=ship.transform.InverseTransformPoint(surface).y;
            float minX=region.min.x-3.5f,maxX=region.max.x+3.5f,minZ=region.min.z-.7f,maxZ=region.max.z+3f;
            log.LogInfo($"FLAT DECK: original ramp footprint X {minX:F1}..{maxX:F1}, Z {minZ:F1}..{maxZ:F1}; verified deck Y={top:F2}; {ramp.Count} stock ramp colliders.");
            int totalVertices=0,failed=0;
            foreach(var f in ship.GetComponentsInChildren<MeshFilter>(true)){
                if(!f||!f.sharedMesh||!Structural(f))continue;
                var source=f.sharedMesh;var b=TransformBounds(ship.transform,f.transform,source.bounds);
                if(b.max.z<minZ||b.min.z>maxZ||b.max.x<minX||b.min.x>maxX||b.max.y<top+.07f)continue;
                Mesh changed=null;
                try{
                    changed=ReadableCopy(source);var vertices=changed.vertices;int count=0;
                    string name=(f.name+" "+source.name).ToLowerInvariant();float height=top+(name.Contains("decal")||name.Contains("marking")||name.Contains("paint")?.025f:0f);
                    for(int i=0;i<vertices.Length;i++){
                        var world=f.transform.TransformPoint(vertices[i]);var q=ship.transform.InverseTransformPoint(world);
                        if(q.z<minZ||q.z>maxZ||q.x<minX||q.x>maxX||q.y<=height+.015f)continue;
                        q.y=height;vertices[i]=f.transform.InverseTransformPoint(ship.transform.TransformPoint(q));count++;
                    }
                    if(count==0){Object.Destroy(changed);continue;}
                    changed.vertices=vertices;changed.RecalculateBounds();changed.RecalculateNormals();
                    changed.name=source.name+"_Patty5_FlatDeck_Runtime";
                    var mc=f.GetComponent<MeshCollider>();if(mc&&mc.sharedMesh!=source)mc=null;
                    meshes.Add(new MeshEdit{Filter=f,Original=source,Changed=changed,Collider=mc});
                    f.sharedMesh=changed;if(mc)mc.sharedMesh=changed;totalVertices+=count;
                    log.LogInfo($"FLAT DECK: lowered {count} vertices in {f.name}/{source.name} (readable={source.isReadable}).");
                }catch(Exception ex){if(changed)Object.Destroy(changed);failed++;log.LogWarning($"FLAT DECK candidate {f.name}/{source.name} could not be modified: {ex.Message}");}
            }
            if(totalVertices==0)throw new InvalidOperationException("No visible structural ramp mesh could be edited; original geometry retained");
            if(failed>0)throw new InvalidOperationException("One or more intersecting structural mesh candidates failed; refusing an incomplete ramp conversion");
            foreach(var c in ramp){
                var old=ColliderFootprint(c);var size=old.size;size.x=Mathf.Max(.2f,size.x+.12f);size.z=Mathf.Max(.2f,size.z+.18f);size.y=.65f;
                Vector3 center=new Vector3(old.center.x,top-size.y*.5f,old.center.z);
                var go=new GameObject("Patty5 flat deck collision - "+c.name);go.layer=c.gameObject.layer;go.transform.SetParent(c.transform,true);
                go.transform.SetPositionAndRotation(ship.transform.TransformPoint(center),ship.transform.rotation);
                var ls=go.transform.lossyScale;var ss=ship.transform.lossyScale;
                var box=go.AddComponent<BoxCollider>();box.size=new Vector3(size.x*Mathf.Abs(ss.x/Mathf.Max(.001f,Mathf.Abs(ls.x))),size.y*Mathf.Abs(ss.y/Mathf.Max(.001f,Mathf.Abs(ls.y))),size.z*Mathf.Abs(ss.z/Mathf.Max(.001f,Mathf.Abs(ls.z))));
                box.sharedMaterial=c.sharedMaterial;box.contactOffset=c.contactOffset;
                colliders.Add(new ColliderEdit{Original=c,Replacement=go,WasEnabled=c.enabled});c.enabled=false;
            }
            var start=ship.transform.InverseTransformPoint(runway.Start.position);var end=originalEnd;end.y=start.y;
            runway.End.position=ship.transform.TransformPoint(end);runway.SkiJump=false;
            AccessTools.Field(typeof(Airbase.Runway),"<Length>k__BackingField")?.SetValue(runway,Vector3.Distance(runway.Start.position,runway.End.position));
            AccessTools.Field(typeof(Airbase.Runway),"direction")?.SetValue(runway,Vector3.zero);
            Physics.SyncTransforms();
            // Verify the actual collision surface across the former ski-jump approach before enabling CAT 1.
            int probes=0;
            for(int i=0;i<=10;i++){
                float t=i/10f;var q=Vector3.Lerp(start,end,t);
                if(q.z<minZ+.5f)continue;
                q.y=top;
                if(!DeckHardware.Probe(ship,ship.transform.TransformPoint(q),ship.transform.up,out var hit)||Mathf.Abs(ship.transform.InverseTransformPoint(hit).y-top)>.45f)
                    throw new InvalidOperationException($"Flat deck collision probe failed at runway fraction {t:F2}");
                probes++;
            }
            if(probes<2)throw new InvalidOperationException("Insufficient runway samples through former ramp");
            Success=true;
            log.LogInfo($"FLAT DECK COMPLETE: {meshes.Count} mesh instances, {totalVertices} altered vertices, {colliders.Count} flat replacement colliders, {failed} candidate failures. SkiJump=false.");
        }
        private static Mesh ReadableCopy(Mesh source){
            if(source.isReadable)return Object.Instantiate(source);
            // Some player-build meshes are GPU-only. Read them into a private runtime mesh, preserving submeshes/UVs.
            if(!SystemInfo.supportsAsyncGPUReadback)throw new InvalidOperationException("GPU-only mesh and readback unavailable");
            var attrs=source.GetVertexAttributes();var data=Mesh.AllocateWritableMeshData(1);bool applied=false;Mesh result=null;
            try{
                var d=data[0];d.SetVertexBufferParams(source.vertexCount,attrs);
                for(int s=0;s<source.vertexBufferCount;s++){
                    using(var buffer=source.GetVertexBuffer(s)){
                        var dest=d.GetVertexData<byte>(s);var request=AsyncGPUReadback.Request(buffer,dest.Length,0);request.WaitForCompletion();if(request.hasError)throw new InvalidOperationException("Vertex GPU readback failed");
                        var raw=request.GetData<byte>();if(raw.Length!=dest.Length)throw new InvalidOperationException("Vertex buffer size mismatch");NativeArray<byte>.Copy(raw,dest);
                    }
                }
                using(var buffer=source.GetIndexBuffer()){
                    d.SetIndexBufferParams(buffer.count,source.indexFormat);
                    var request=AsyncGPUReadback.Request(buffer,buffer.count*buffer.stride,0);request.WaitForCompletion();if(request.hasError)throw new InvalidOperationException("Index GPU readback failed");
                    if(source.indexFormat==IndexFormat.UInt16){var raw=request.GetData<ushort>();var dst=d.GetIndexData<ushort>();if(raw.Length!=dst.Length)throw new InvalidOperationException("Index size mismatch");NativeArray<ushort>.Copy(raw,dst);}
                    else{var raw=request.GetData<uint>();var dst=d.GetIndexData<uint>();if(raw.Length!=dst.Length)throw new InvalidOperationException("Index size mismatch");NativeArray<uint>.Copy(raw,dst);}
                }
                d.subMeshCount=source.subMeshCount;for(int i=0;i<source.subMeshCount;i++)d.SetSubMesh(i,source.GetSubMesh(i),MeshUpdateFlags.DontRecalculateBounds|MeshUpdateFlags.DontValidateIndices);
                result=new Mesh();Mesh.ApplyAndDisposeWritableMeshData(data,result,MeshUpdateFlags.DontRecalculateBounds|MeshUpdateFlags.DontValidateIndices);applied=true;result.bounds=source.bounds;return result;
            }catch{if(result)Object.Destroy(result);throw;}finally{if(!applied)data.Dispose();}
        }
        public void Dispose(){
            foreach(var e in colliders){if(e.Original)e.Original.enabled=e.WasEnabled;if(e.Replacement){var c=e.Replacement.GetComponent<Collider>();if(c)c.enabled=false;Object.Destroy(e.Replacement);}}colliders.Clear();
            foreach(var e in meshes){if(e.Filter)e.Filter.sharedMesh=e.Original;if(e.Collider)e.Collider.sharedMesh=e.Original;if(e.Changed)Object.Destroy(e.Changed);}meshes.Clear();
            if(ship&&runway!=null&&runway.End){runway.End.position=ship.transform.TransformPoint(originalEnd);runway.SkiJump=originalSki;AccessTools.Field(typeof(Airbase.Runway),"<Length>k__BackingField")?.SetValue(runway,originalLength);AccessTools.Field(typeof(Airbase.Runway),"direction")?.SetValue(runway,Vector3.zero);}
            Success=false;
        }
    }
}

