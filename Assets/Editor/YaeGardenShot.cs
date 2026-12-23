using System;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;

// All camera, particle and background samples are deterministic functions of source PTS.
// No play mode, asset mutation or global render configuration changes.
sealed class YaeGardenShot : IDisposable
{
    readonly Camera camera;
    readonly Transform stage;
    readonly Transform actor;
    readonly GameObject board;
    readonly Material paper;
    readonly Texture2D garden;
    readonly float[] guide;
    readonly Mesh petals;
    readonly Material petalMat;
    readonly GameObject floating;
    readonly bool original;
    const int Count=61;
    readonly Vector3[] pos=new Vector3[Count*4];
    readonly Color[] tint=new Color[Count*4];
    static readonly int Drift=Shader.PropertyToID("_Drift");

    public YaeGardenShot(string work,Camera cam,Transform space,Transform subject,GameObject screen,bool match)
    {
        camera=cam;stage=space;actor=subject;board=screen;original=match;
        if(match)return;
        var keys=File.ReadAllBytes(Path.Combine(work,"final/camera.bin"));
        if(keys.Length!=902*7*4)throw new InvalidDataException("Shot timing and clip differ");
        guide=new float[keys.Length/4];Buffer.BlockCopy(keys,0,guide,0,keys.Length);
        garden=new Texture2D(2,2,TextureFormat.RGBA32,true,false);
        if(!garden.LoadImage(File.ReadAllBytes(Path.Combine(work,"stage/moon-garden.png")),true))throw new IOException("Garden image unreadable");
        garden.wrapMode=TextureWrapMode.Clamp;garden.filterMode=FilterMode.Trilinear;
        paper=MaterialFor("YaeGarden");paper.mainTexture=garden;screen.GetComponent<Renderer>().sharedMaterial=paper;
        petalMat=MaterialFor("YaePetal");
        floating=new GameObject("Sakura drift");floating.transform.SetParent(cam.transform,false);
        var renderer=floating.AddComponent<MeshRenderer>();renderer.sharedMaterial=petalMat;
        renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
        petals=new Mesh { name="Sakura drift" };petals.MarkDynamic();
        var uv=new Vector2[Count*4];var indices=new int[Count*6];
        for(int i=0;i<Count;i++){
            int v=i*4,j=i*6;
            uv[v]=new Vector2(-1,-1);uv[v+1]=new Vector2(1,-1);uv[v+2]=new Vector2(1,1);uv[v+3]=new Vector2(-1,1);
            indices[j]=v;indices[j+1]=v+1;indices[j+2]=v+2;indices[j+3]=v;indices[j+4]=v+2;indices[j+5]=v+3;
        }
        petals.vertices=pos;petals.uv=uv;petals.triangles=indices;floating.AddComponent<MeshFilter>().sharedMesh=petals;
        camera.nearClipPlane=.27f;camera.farClipPlane=8f;
        camera.fieldOfView=32f;
    }
    static Material MaterialFor(string name)
    {
        var shader=AssetDatabase.LoadAssetAtPath<Shader>("Assets/Editor/"+name+".shader");
        if(!shader||!shader.isSupported||ShaderUtil.ShaderHasError(shader))throw new InvalidOperationException(name+" unavailable");
        return new Material(shader);
    }
    public void Frame(int i)
    {
        if(original)return;
        int j=i*7;float time=i/30f,h=guide[j+2],az=guide[j+3],elev=guide[j+6];
        var focus=stage.TransformPoint(new Vector3(guide[j+5],guide[j+4],0));
        actor.localPosition=new Vector3(guide[j],guide[j+1],0);
        var turn=Quaternion.Euler(elev,az,0);float scale=2f*Mathf.Tan(camera.fieldOfView*Mathf.Deg2Rad*.5f);
        camera.transform.SetPositionAndRotation(focus-turn*Vector3.forward*(h/scale),turn);
        board.transform.localPosition=Vector3.forward*6f;
        board.transform.localScale=new Vector3(6*scale*camera.aspect,6*scale,1)*1.0003f;
        float wide=Mathf.InverseLerp(1.12f,1.87f,h);
        paper.SetVector(Drift,new Vector4(az*.00165f,-elev*.0028f,.883f+.062f*wide,2.05f-wide*.98f));
        for(int k=0;k<Count;k++){
            bool light=k<31,near=k>=56;float salt=k*13.0703f+1.91f;
            float phase=salt+time*(.47f+.11f*Mathf.Sin(salt));
            float z=near?.91f:4.23f+.32f*Mathf.Sin(salt);
            float y=Mathf.Repeat(salt*.631f+(light?.011f:near?-.129f:-.055f)*time+.026f*Mathf.Sin(phase),1.23f)-.10f;
            float x=Mathf.Repeat(k*.6180339f+time*(light?.014f:near?.069f:.035f)+.14f*Mathf.Sin(phase*.84f)+az*(near?-.0075f:-.0024f),1.3f)-.15f;
            float angle=light?0f:.81f*Mathf.Cos(phase*1.8f)+time*(near?1.9f:.72f);
            float r=(light?.0043f:near?.018f:.0062f)*(1f+.38f*Mathf.Cos(salt*2.1f));
            float a=light?.28f+.17f*Mathf.Cos(phase*2.6f):near?.54f:.77f;
            if(near)a*=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.22f,.44f,Mathf.Abs(x-.5f)));
            var c=new Color(.92f,near?.38f:.13f,light?0f:1f,a);
            var unit=z*scale;var center=new Vector3(unit*camera.aspect*(x-.5f),unit*(y-.5f),z);
            var u=new Vector3(Mathf.Cos(angle),Mathf.Sin(angle),0)*r*unit;
            var v=new Vector3(-u.y,u.x,0);
            if(!light)u*=.28f+.72f*Mathf.Abs(Mathf.Cos(phase*1.87f));
            int slot=k*4;pos[slot]=center-u-v;pos[slot+1]=center+u-v;pos[slot+2]=center+u+v;pos[slot+3]=center-u+v;
            tint[slot]=tint[slot+1]=tint[slot+2]=tint[slot+3]=c;
        }
        petals.vertices=pos;petals.colors=tint;petals.bounds=new Bounds(Vector3.forward*2.7f,Vector3.one*7f);
    }
    public void Dispose()
    {
        if(original)return;
        UnityEngine.Object.DestroyImmediate(floating);UnityEngine.Object.DestroyImmediate(petals);
        UnityEngine.Object.DestroyImmediate(petalMat);UnityEngine.Object.DestroyImmediate(paper);UnityEngine.Object.DestroyImmediate(garden);
    }
}