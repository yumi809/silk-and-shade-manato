using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

// Bake the exact reference skin in actor-local metres, independent of the film's dolly zoom.
public static class YaeClothCapture
{
    public static void Run()=>Capture(false);
    public static void Corrected()=>Capture(true);
    static void Capture(bool corrected)
    {
        string work=Path.GetFullPath(Environment.GetEnvironmentVariable("YAE_FILM_WORK")??"Build/YaeReferenceFilm/work");
        var actor=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/AssetsRaw/YaeMiko/Resources/StarRail/Adapted/YaeMiko.prefab"));
        try
        {
            var all=actor.GetComponentsInChildren<Transform>(true).GroupBy(t=>t.name).ToDictionary(g=>g.Key,g=>g.First());
            var skin=actor.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(r=>r.name=="Body");
            var original=skin.sharedMesh;var baked=new Mesh();
            var points=new System.Collections.Generic.List<Vector3>(original.vertexCount);
            Action<BinaryWriter,Vector3> put=(o,v)=>{o.Write(v.x);o.Write(v.y);o.Write(v.z);};
            using(var data=new BinaryWriter(File.Create(Path.Combine(work,"cloth-topology.bin"))))
            using(var anim=new BinaryWriter(File.Create(Path.Combine(work,corrected?"cloth-fixed.bin":"cloth-source.bin"))))
            using(var b=new BinaryReader(File.OpenRead(Path.Combine(work,corrected?"cloth-motion.bin":"motion.bin"))))
            {
                var rig=skin.bones; data.Write(original.vertexCount);data.Write(original.subMeshCount);data.Write(rig.Length);
                foreach(var t in rig){data.Write(t.name);put(data,t.position);}
                skin.BakeMesh(baked);baked.GetVertices(points);
                foreach(var v in points)put(data,skin.transform.TransformPoint(v));
                foreach(var t in original.uv){data.Write(t.x);data.Write(t.y);}
                foreach(var wt in original.boneWeights){data.Write(wt.boneIndex0);data.Write(wt.boneIndex1);data.Write(wt.boneIndex2);data.Write(wt.boneIndex3);data.Write(wt.weight0);data.Write(wt.weight1);data.Write(wt.weight2);data.Write(wt.weight3);}
                for(int sub=0;sub<original.subMeshCount;sub++){
                    data.Write(skin.sharedMaterials[sub].name);var idx=original.GetTriangles(sub);data.Write(idx.Length);foreach(int j in idx)data.Write(j);
                }
                int frames=b.ReadInt32(),nb=b.ReadInt32();b.ReadSingle();
                var bones=new Transform[nb];
                for(int j=0;j<nb;j++){var s=new StringBuilder();byte ch;while((ch=b.ReadByte())!=0)s.Append((char)ch);bones[j]=all[s.ToString()];}
                anim.Write(frames);
                var flat=new float[original.vertexCount*3];var packed=new byte[flat.Length*4];
                for(int i=0;i<frames;i++){
                    b.ReadSingle();var anchor=new Vector3(b.ReadSingle(),b.ReadSingle(),b.ReadSingle());put(anim,anchor);
                    for(int j=0;j<nb;j++)bones[j].localRotation=new Quaternion(b.ReadSingle(),b.ReadSingle(),b.ReadSingle(),b.ReadSingle());
                    foreach(var t in rig)put(anim,t.position);
                    skin.BakeMesh(baked);baked.GetVertices(points);var mat=skin.transform.localToWorldMatrix;
                    for(int j=0;j<points.Count;j++){var v=mat.MultiplyPoint3x4(points[j]);flat[3*j]=v.x;flat[3*j+1]=v.y;flat[3*j+2]=v.z;}
                    Buffer.BlockCopy(flat,0,packed,0,packed.Length);anim.Write(packed);
                }
            }
            Debug.Log("CLOTH capture complete "+original.vertexCount+" vertices");
        }finally{UnityEngine.Object.DestroyImmediate(actor);}
    }
}