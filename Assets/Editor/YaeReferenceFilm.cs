using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Globalization;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Offline camera only. Does not save the scene or edit the character prefab.
public static class YaeReferenceFilm
{
    const string Prefab = "Assets/AssetsRaw/YaeMiko/Resources/StarRail/Adapted/YaeMiko.prefab";
    public static void Render() => RenderPass(false);
    public static void RenderCloth() => RenderPass(true);
    public static void Master() => RenderPass(true,true);
    static void RenderPass(bool cloth,bool film=false)
    {
        var work=Path.GetFullPath(Environment.GetEnvironmentVariable("YAE_FILM_WORK")??"Build/YaeReferenceFilm/work");
        string selected=Environment.GetEnvironmentVariable("YAE_FILM_FRAMES");
        var requested=string.IsNullOrEmpty(selected)?null:new HashSet<int>(selected.Split(',').Select(int.Parse));
        bool sameCamera=film&&Environment.GetEnvironmentVariable("YAE_MATCH_CAMERA")=="1";
        bool pickup=film&&Environment.GetEnvironmentVariable("YAE_PICKUP")=="1";
        int width=film?(sameCamera?720:1440):(requested==null||cloth?720:360), height=width*16/9;
        string dest=film?Path.Combine(work,"final",sameCamera?"fixed-shot":requested!=null?"proof":"frames"):Path.Combine(work,requested==null?"frames":cloth?"cloth-preview":"preview");Directory.CreateDirectory(dest);
        EditorSceneManager.OpenScene("Assets/Scenes/Main.unity");
        var cam=Camera.main;
        foreach(var item in UnityEngine.Object.FindObjectsOfType<Renderer>()) item.enabled=false;
        foreach(var item in UnityEngine.Object.FindObjectsOfType<Canvas>()) item.enabled=false;
        foreach(var item in UnityEngine.Object.FindObjectsOfType<CharacterLight>()) item.UpdateCharacterLightParams();
        foreach(var o in cam.GetComponents<MonoBehaviour>()) if(!(o is UniversalAdditionalCameraData))o.enabled=false;
        cam.enabled=false; cam.nearClipPlane=.025f;cam.farClipPlane=30;
        cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.23f,.15f,.26f);
        cam.aspect=9f/16;cam.transform.SetPositionAndRotation(new Vector3(0,1.24f,-1.5f),Quaternion.identity);
        cam.useOcclusionCulling=false; cam.allowMSAA=true;
        var stage=new GameObject("Film space").transform;stage.SetPositionAndRotation(cam.transform.position,Quaternion.Euler(0,180,0));
        var actor=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Prefab),stage,false);
        var transforms=actor.GetComponentsInChildren<Transform>(true).GroupBy(t=>t.name).ToDictionary(g=>g.Key,g=>g.First());
        var skin=actor.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        foreach(var r in skin){r.updateWhenOffscreen=true;r.localBounds=new Bounds(Vector3.zero,Vector3.one*1000); }
        var baked=new Mesh[skin.Length];var display=new MeshRenderer[skin.Length];
        for(int k=0;k<skin.Length;k++)
        {
            var src=skin[k];var proxy=new GameObject("Offline "+src.name);
            proxy.layer=src.gameObject.layer;proxy.transform.SetParent(src.transform,false);
            baked[k]=new Mesh();baked[k].MarkDynamic();proxy.AddComponent<MeshFilter>().sharedMesh=baked[k];
            display[k]=proxy.AddComponent<MeshRenderer>();display[k].sharedMaterials=src.sharedMaterials;
            display[k].shadowCastingMode=src.shadowCastingMode;display[k].receiveShadows=src.receiveShadows;
            display[k].enabled=src.enabled;src.enabled=false;
        }
        var faceIndex=Array.FindIndex(skin,k=>k.name=="Face");skin[faceIndex].BakeMesh(baked[faceIndex]);baked[faceIndex].RecalculateBounds();
        Debug.Log("FILM rest face offset "+stage.InverseTransformVector(skin[faceIndex].transform.TransformPoint(baked[faceIndex].bounds.center)-transforms["Bip001 Head"].position));
        var face=display.Where(r=>r.sharedMaterials.Any(m=>m&&m.HasProperty("_HeadForward"))).ToArray();
        var head=transforms["Bip001 Head"];var headAxis=head.InverseTransformDirection(stage.forward);
        var block=new MaterialPropertyBlock();var hip=transforms["Bip001 Pelvis"];
        var backdrop=GameObject.CreatePrimitive(PrimitiveType.Quad);backdrop.transform.SetParent(cam.transform,false);
        var bgShader=AssetDatabase.LoadAssetAtPath<Shader>("Assets/Editor/YaeFilmStage.shader");
        if(!bgShader||!bgShader.isSupported)throw new InvalidDataException("Stage shader missing");
        var bg=new Material(bgShader);backdrop.GetComponent<Renderer>().sharedMaterial=bg;
        if(film&&!sameCamera)cam.GetUniversalAdditionalCameraData().antialiasing=AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        backdrop.GetComponent<Renderer>().shadowCastingMode=ShadowCastingMode.Off;
        backdrop.transform.localPosition=new Vector3(0,0,6);
        var rt=new RenderTexture(width,height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
        rt.Create();cam.targetTexture=rt;var read=new Texture2D(width,height,TextureFormat.RGB24,false);
        int bodyIndex=Array.FindIndex(skin,r=>r.name=="Body");
        using(var shot=film?new YaeGardenShot(work,cam,stage,actor.transform,backdrop,sameCamera):null)
        using(var silk=cloth?new YaeClothPlayback(Path.Combine(work,pickup?"final/pickup-silk.bin":film?"final/resolved.bin":requested!=null&&Environment.GetEnvironmentVariable("YAE_CLOTH_TEST")=="1"?"cloth-test.bin":"cloth.bin"),skin[bodyIndex].sharedMesh,skin[bodyIndex].sharedMaterials,film):null)
        using(var br=new BinaryReader(File.OpenRead(Path.Combine(work,pickup?"final/pickup-motion.bin":film?"final/cloth-motion.bin":cloth?"cloth-motion.bin":"motion.bin"))))
        {
            if(cloth){display[bodyIndex].GetComponent<MeshFilter>().sharedMesh=silk.DrawMesh;display[bodyIndex].sharedMaterials=silk.Materials;}
            int frames=br.ReadInt32(),count=br.ReadInt32();float f=br.ReadSingle();
            cam.fieldOfView=2*Mathf.Atan(640f/f)*Mathf.Rad2Deg;
            backdrop.transform.localScale=new Vector3(6*720f/f,6*1280f/f,1)*1.005f;
            var bones=new Transform[count];
            for(int j=0;j<count;j++)
            {
                var name=new StringBuilder();byte c;while((c=br.ReadByte())!=0)name.Append((char)c);
                bones[j]=transforms[name.ToString()];
            }
            Debug.Log("FILM start "+frames+" / "+count+" bones / "+QualitySettings.activeColorSpace+" / "+SystemInfo.graphicsDeviceName+" / renderers="+skin.Length);
            using(var audit=new StreamWriter(Path.Combine(film?Path.Combine(work,"final"):work,sameCamera?"fixed-shot.csv":requested==null?"projection.csv":"preview-projection.csv"),false,Encoding.UTF8))
            {
                audit.WriteLine("frame,point,x,y");
                string[] labels={"L UpperArm","R UpperArm","L Forearm","R Forearm","L Hand","R Hand","L Thigh","R Thigh","L Calf","R Calf","L Foot","R Foot"};
                for(int i=0;i<frames;i++)
                {
                    f=br.ReadSingle();cam.fieldOfView=film&&!sameCamera?32f:2*Mathf.Atan(640f/f)*Mathf.Rad2Deg;
                    backdrop.transform.localScale=new Vector3(6*720f/f,6*1280f/f,1)*1.005f;
                    var anchor=new Vector3(br.ReadSingle(),br.ReadSingle(),br.ReadSingle());
                    if(requested!=null&&!requested.Contains(i)){br.BaseStream.Seek(count*16,SeekOrigin.Current);continue;}
                    for(int j=0;j<count;j++)bones[j].localRotation=new Quaternion(br.ReadSingle(),br.ReadSingle(),br.ReadSingle(),br.ReadSingle());
                    actor.transform.localPosition=Vector3.zero;
                    actor.transform.position+=stage.TransformPoint(anchor)-hip.position;
                    shot?.Frame(i);
                    var v=head.TransformDirection(headAxis);
                    foreach(var r in face){r.GetPropertyBlock(block);block.SetVector("_HeadForward",new Vector4(v.x,v.y,v.z,1));r.SetPropertyBlock(block);}
                    for(int k=0;k<skin.Length;k++) {skin[k].BakeMesh(baked[k]);baked[k].RecalculateBounds();}
                    if(cloth)silk.Apply(i,baked[bodyIndex],skin[bodyIndex].transform.worldToLocalMatrix*actor.transform.localToWorldMatrix);
                    bg.SetFloat("_FilmTime",i/30f);
                    if(i==0||(requested!=null&&i==requested.Min()))cam.Render();
                    if(requested!=null)
                    {
                        var rr=Array.FindIndex(skin,k=>k.name=="Face");
                        var pp=cam.WorldToViewportPoint(display[rr].transform.TransformPoint(baked[rr].bounds.center));
                        var hh=cam.WorldToViewportPoint(head.position);var ha=cam.WorldToViewportPoint(transforms["Bip001 L Hand"].position);
                        Debug.Log("FILM CHECK "+i+" face="+pp+" head="+hh+" hand="+ha);
                    }
                    cam.Render();RenderTexture.active=rt;read.ReadPixels(new Rect(0,0,width,height),0,0);read.Apply(false,false);
                    File.WriteAllBytes(Path.Combine(dest,i.ToString("D4")+".jpg"),read.EncodeToJPG(film?99:96));
                    foreach(var lab in labels)
                    {
                        var pt=cam.WorldToViewportPoint(transforms["Bip001 "+lab].position);
                        audit.WriteLine(string.Format(CultureInfo.InvariantCulture,"{0},{1},{2:F3},{3:F3}",i,lab,pt.x*width,(1-pt.y)*height));
                    }
                    if(i%90==0)Debug.Log("FILM frame "+i);
                }
            }
        }
        RenderTexture.active=null;cam.targetTexture=null;rt.Release();Debug.Log("FILM finished");
    }

    // Generic Transform curves bind to the existing prefab. Root distance is recorded
    // relative to frame zero; the renderer's changing lens is not part of a character clip.
    public static void ExportClip()
    {
        var work=Path.GetFullPath(Environment.GetEnvironmentVariable("YAE_FILM_WORK")??"Build/YaeReferenceFilm/work");
        const string asset="Assets/AssetsRaw/YaeMiko/Generated/YaeReferenceDance.anim";
        if(File.Exists(asset))throw new IOException("Animation destination already exists: "+asset);
        var actor=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Prefab));
        try
        {
            var map=actor.GetComponentsInChildren<Transform>(true).GroupBy(t=>t.name).ToDictionary(g=>g.Key,g=>g.First());
            using(var br=new BinaryReader(File.OpenRead(Path.Combine(work,"motion.bin"))))
            {
                int frames=br.ReadInt32(),k=br.ReadInt32();br.ReadSingle();
                var paths=new string[k];var joints=new Transform[k];var rotations=new Quaternion[k][];
                var offset=new Vector3[frames+1];
                for(int j=0;j<k;j++)
                {
                    var name=new StringBuilder();byte ch;while((ch=br.ReadByte())!=0)name.Append((char)ch);
                    joints[j]=map[name.ToString()];paths[j]=AnimationUtility.CalculateTransformPath(joints[j],actor.transform);
                    rotations[j]=new Quaternion[frames+1];
                }
                for(int i=0;i<frames;i++)
                {
                    br.ReadSingle();offset[i]=new Vector3(br.ReadSingle(),br.ReadSingle(),br.ReadSingle());
                    for(int j=0;j<k;j++)rotations[j][i]=new Quaternion(br.ReadSingle(),br.ReadSingle(),br.ReadSingle(),br.ReadSingle());
                }
                offset[frames]=offset[frames-1];
                var first=offset[0];for(int i=0;i<=frames;i++)offset[i]-=first;
                var clip=new AnimationClip {name="绯樱踏拍",frameRate=30f};
                var curves=new List<AnimationCurve>();var bindings=new List<EditorCurveBinding>();
                List<int> Reduce(Func<int,int,int,float> error,float limit)
                {
                    var ids=new List<int>{0,frames};var stack=new Stack<Vector2Int>();stack.Push(new Vector2Int(0,frames));
                    while(stack.Count>0)
                    {
                        var v=stack.Pop();int chosen=-1;float high=limit;
                        for(int h=v.x+1;h<v.y;h++){float e=error(v.x,v.y,h);if(e>high){high=e;chosen=h;}}
                        if(chosen<0)continue;
                        ids.Add(chosen);stack.Push(new Vector2Int(v.x,chosen));stack.Push(new Vector2Int(chosen,v.y));
                    }
                    ids.Sort();return ids;
                }
                void Channel(string path,string property,List<int> ids,Func<int,float> value)
                {
                    var keys=new Keyframe[ids.Count];
                    for(int u=0;u<ids.Count;u++)
                    {
                        int t=ids[u];float v=value(t);
                        float left=u==0?0:(v-value(ids[u-1]))*30/(t-ids[u-1]);
                        float right=u==ids.Count-1?0:(value(ids[u+1])-v)*30/(ids[u+1]-t);
                        keys[u]=new Keyframe(t/30f,v,left,right);
                    }
                    bindings.Add(EditorCurveBinding.FloatCurve(path,typeof(Transform),property));curves.Add(new AnimationCurve(keys));
                }
                for(int j=0;j<k;j++)
                {
                    var rr=rotations[j];rr[frames]=rr[frames-1];
                    var ids=Enumerable.Range(0,frames+1).ToList();
                    for(int axis=0;axis<4;axis++)
                    {
                        int d=axis;Channel(paths[j],"m_LocalRotation."+"xyzw"[d],ids,i=>rr[i][d]);
                    }
                }
                var rootIds=Reduce((s,e,h)=>Vector3.Distance(offset[h],Vector3.Lerp(offset[s],offset[e],(float)(h-s)/(e-s))),.0008f);
                for(int axis=0;axis<3;axis++){int d=axis;Channel("","m_LocalPosition."+"xyz"[d],rootIds,i=>offset[i][d]);}
                AnimationUtility.SetEditorCurves(clip,bindings.ToArray(),curves.ToArray());
                UnityEditorInternal.InternalEditorUtility.SaveToSerializedFileAndForget(new UnityEngine.Object[]{clip},Path.GetFullPath(asset),false);
                AssetDatabase.ImportAsset(asset,ImportAssetOptions.ForceSynchronousImport);
                var loaded=AssetDatabase.LoadAssetAtPath<AnimationClip>(asset);
                if(Mathf.Abs(loaded.length-frames/30f)>.0001f)throw new InvalidDataException("Clip duration");
                float maxDegrees=0,maxRoot=0;string worst="";
                for(int i=0;i<frames;i++)
                {
                    loaded.SampleAnimation(actor,i/30f);
                    for(int j=0;j<k;j++){float diff=Quaternion.Angle(joints[j].localRotation,rotations[j][i]);if(diff>maxDegrees){maxDegrees=diff;worst=joints[j].name+"@"+i;}}
                    maxRoot=Mathf.Max(maxRoot,Vector3.Distance(actor.transform.localPosition,offset[i]));
                }
                Debug.Log("FILM CLIP roundtrip frames="+frames+" joints="+k+" maxDegrees="+maxDegrees+" maxRootMetres="+maxRoot+" worst="+worst);
                if(maxDegrees>1.1f || maxRoot>.0015f)throw new InvalidDataException("Clip roundtrip exceeded tolerance");
            }
        }
        finally{UnityEngine.Object.DestroyImmediate(actor);}
    }
}
