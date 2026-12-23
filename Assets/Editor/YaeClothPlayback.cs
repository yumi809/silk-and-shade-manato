using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Vertex offsets are baked in actor-local metres. UV seams and material slots
// stay independent; new render vertices interpolate the original texture charts.
sealed class YaeClothPlayback : IDisposable
{
    readonly BinaryReader input;
    readonly int frameCount,baseCount,total,recordBytes;
    readonly long start;
    readonly int[] newA,newB,dynamicIds,tri;
    readonly List<Vector3> sourceP=new List<Vector3>(),sourceN=new List<Vector3>();
    readonly List<Vector4> sourceT=new List<Vector4>();
    readonly Vector3[] p,n,raw,normal0,normal1;
    readonly Vector4[] t;
    readonly byte[] bytes;
    internal readonly Mesh DrawMesh;
    internal Material[] Materials {get;private set;}
    Material lining,skirt;
    public YaeClothPlayback(string file,Mesh original,Material[] materials,bool film=false)
    {
        input=new BinaryReader(File.OpenRead(file));if(input.ReadInt32()!=0x334c4359)throw new InvalidDataException("Cloth cache version");
        frameCount=input.ReadInt32();baseCount=input.ReadInt32();int add=input.ReadInt32(),changed=input.ReadInt32(),ns=input.ReadInt32();
        if(baseCount!=original.vertexCount||ns!=original.subMeshCount||frameCount<1||frameCount>902)throw new InvalidDataException("Cloth cache topology");
        newA=new int[add];newB=new int[add];for(int i=0;i<add;i++){newA[i]=input.ReadInt32();newB[i]=input.ReadInt32();}
        total=baseCount+add;dynamicIds=ReadIndices(changed);var indices=new int[ns][];
        for(int j=0;j<ns;j++){int count=input.ReadInt32();indices[j]=count<0?original.GetTriangles(j):ReadIndices(count);}
        tri=ReadIndices(input.ReadInt32());start=input.BaseStream.Position;recordBytes=changed*6;bytes=new byte[recordBytes];
        if(input.BaseStream.Length!=start+(long)recordBytes*frameCount)throw new InvalidDataException("Truncated cloth cache");
        p=new Vector3[total];raw=new Vector3[total];n=new Vector3[total];t=new Vector4[total];normal0=new Vector3[total];normal1=new Vector3[total];
        DrawMesh=new Mesh{name="Simulated silk",indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};DrawMesh.MarkDynamic();
        DrawMesh.vertices=p;
        for(int channel=0;channel<8;channel++){
            var uv=new List<Vector4>();original.GetUVs(channel,uv);if(uv.Count==0)continue;
            for(int k=0;k<add;k++)uv.Add((uv[newA[k]]+uv[newB[k]])*.5f);DrawMesh.SetUVs(channel,uv);
        }
        var colors=new List<Color>();original.GetColors(colors);
        if(colors.Count>0){for(int k=0;k<add;k++)colors.Add((colors[newA[k]]+colors[newB[k]])*.5f);DrawMesh.SetColors(colors);}
        int body=Array.FindIndex(materials,m=>m&&m.name=="Yae_Body");
        if(body<0) throw new InvalidDataException("Missing original Yae body material");
        var panels=new HashSet<(int,int,int)>();for(int j=0;j<tri.Length;j+=3)panels.Add((tri[j],tri[j+1],tri[j+2]));
        var fixedPart=new List<int>();var clothPart=new List<int>();
        for(int j=0;j<indices[body].Length;j+=3){int a=indices[body][j],b=indices[body][j+1],c=indices[body][j+2];var list=panels.Contains((a,b,c))?clothPart:fixedPart;list.Add(a);list.Add(b);list.Add(c);}
        DrawMesh.subMeshCount=ns+1;for(int j=0;j<ns;j++)DrawMesh.SetTriangles(j==body?fixedPart.ToArray():indices[j],j,false);
        DrawMesh.SetTriangles(clothPart,ns,false);Materials=new Material[ns+1];Array.Copy(materials,Materials,ns);
        lining=new Material(materials[body]);lining.name="Yae fabric lining";lining.SetFloat("_CullMode",0);
        lining.EnableKeyword("_BACK_FACE");lining.SetFloat("_BACK_FACE",1);lining.SetFloat("_UseBackFaceUV2",0);Materials[ns]=lining;
        if(film){
            // The inverted hull on a thin double-sided sheet can paint the opposite
            // surface on top of the fabric. Leave the outline on hair, skin and trim.
            int dress=Array.FindIndex(materials,m=>m&&m.name=="Yae_Dress");
            if(dress<0)throw new InvalidDataException("Dress material missing");
            skirt=new Material(materials[dress]);Materials[dress]=skirt;
            foreach(var m in new[]{lining,skirt}){
                m.SetFloat("_OutlineType",0);
                m.SetFloat("_CullMode",0);
                m.EnableKeyword("_BACK_FACE");
            }
        }
    }
    int[] ReadIndices(int count){var a=new int[count];Buffer.BlockCopy(input.ReadBytes(count*4),0,a,0,count*4);return a;}
    public void Apply(int frame,Mesh bake,Matrix4x4 actorToMesh)
    {
        if(frame<0||frame>=frameCount)throw new InvalidDataException("Missing simulated frame "+frame);
        bake.GetVertices(sourceP);bake.GetNormals(sourceN);bake.GetTangents(sourceT);
        sourceP.CopyTo(raw);sourceN.CopyTo(n);sourceT.CopyTo(t);
        for(int i=0;i<newA.Length;i++){int j=baseCount+i;raw[j]=(raw[newA[i]]+raw[newB[i]])*.5f;
            n[j]=(n[newA[i]]+n[newB[i]]).normalized;t[j]=(t[newA[i]]+t[newB[i]])*.5f;}
        Array.Copy(raw,p,total);input.BaseStream.Seek(start+(long)frame*recordBytes,SeekOrigin.Begin);
        if(input.Read(bytes,0,recordBytes)!=recordBytes)throw new EndOfStreamException("Cloth frame");
        for(int i=0;i<dynamicIds.Length;i++){
            int j=dynamicIds[i],a=i*6;var d=new Vector3(BitConverter.ToInt16(bytes,a),BitConverter.ToInt16(bytes,a+2),BitConverter.ToInt16(bytes,a+4));
            p[j]+=actorToMesh.MultiplyVector(d*.00004f);normal0[j]=normal1[j]=Vector3.zero;
        }
        for(int j=0;j<tri.Length;j+=3){int a=tri[j],b=tri[j+1],c=tri[j+2];
            var x=Vector3.Cross(raw[b]-raw[a],raw[c]-raw[a]);var y=Vector3.Cross(p[b]-p[a],p[c]-p[a]);
            normal0[a]+=x;normal0[b]+=x;normal0[c]+=x;normal1[a]+=y;normal1[b]+=y;normal1[c]+=y;}
        foreach(int i in dynamicIds){
            if(normal0[i].sqrMagnitude<1e-14f||normal1[i].sqrMagnitude<1e-14f)continue;
            var turn=Quaternion.FromToRotation(normal0[i],normal1[i]);n[i]=turn*n[i];Vector3 tang=turn*(Vector3)t[i];
            t[i]=new Vector4(tang.x,tang.y,tang.z,t[i].w);
        }
        DrawMesh.vertices=p;DrawMesh.normals=n;DrawMesh.tangents=t;DrawMesh.RecalculateBounds();
    }
    public void Dispose(){input.Dispose();UnityEngine.Object.DestroyImmediate(DrawMesh);UnityEngine.Object.DestroyImmediate(lining);if(skirt)UnityEngine.Object.DestroyImmediate(skirt);}
}