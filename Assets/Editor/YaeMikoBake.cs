using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class YaeMikoBake
{
    const string Root="Assets/AssetsRaw/YaeMiko/";
    const string LocalCatalog="Assets/AssetsRaw/StarRail/Resources/StarRail/Catalog.json";
    const string Prefab=Root+"Resources/StarRail/Adapted/YaeMiko.prefab";
    const string Generated=Root+"Generated/";

    [Serializable] sealed class Parameters {public Part[] parts;}
    [Serializable] sealed class Part {public string part;public Scalar[] floats;public Tint[] colors;}
    [Serializable] sealed class Scalar {public string name;public float value;}
    [Serializable] sealed class Tint {public string name;public Color value;}
    [Serializable] sealed class Roster {public string[] ids;}

    static void Require(bool ok,string detail){if(!ok)throw new InvalidDataException(detail);}
    static Transform Bone(GameObject root,string name)
    {
        var found=root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name==name);
        Require(found,"Missing authored bone "+name);
        return found;
    }
    static Texture2D Tex(string id)
    {
        var t=AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"Textures/"+id+".png");
        Require(t,"Missing texture "+id);return t;
    }

    static Material MaterialFor(Part part,Shader body,Shader face)
    {
        bool isFace=part.part=="Face";
        string key=part.part=="Dress"?"Body":part.part;
        var material=new Material(isFace?face:body){name="Yae_"+part.part};
        var shader=material.shader;
        foreach(var f in part.floats)
        {
            int i=shader.FindPropertyIndex(f.name);
            if(i<0)continue;
            var type=shader.GetPropertyType(i);
            if(type==ShaderPropertyType.Float||type==ShaderPropertyType.Range)material.SetFloat(f.name,f.value);
        }
        foreach(var c in part.colors)
        {
            int i=shader.FindPropertyIndex(c.name);
            if(i<0)continue;
            var type=shader.GetPropertyType(i);
            if(type==ShaderPropertyType.Color)material.SetColor(c.name,c.value);
            else if(type==ShaderPropertyType.Vector)material.SetVector(c.name,(Vector4)c.value);
        }
        material.SetTexture("_MainTex",Tex(key+"_Diffuse"));
        material.SetTexture("_LightMapTex",Tex(isFace ? "FaceMap" : key+"_LightMap"));
        if(material.HasProperty("_MTMap"))material.SetTexture("_MTMap",Tex("MetalMap"));
        if(!isFace)material.SetTexture("_PackedShadowRampTex",Tex(key+"_Ramp"));
        if(isFace)
        {
            // Staged filenames are historical. The 1024 square grayscale
            // atlas contains the directional SDF, the 512 atlas holds IDs.
            material.SetTexture("_FaceMapTex",Tex("Face_LightMap"));
            material.SetFloat("_FaceMapSoftness",.028f);
            material.SetFloat("_FaceMapRotateOffset",-.055f);
            material.SetVector("_HeadForward",new Vector4(0,0,1,1));
        }
        else material.SetFloat("_WardrobePart",part.part=="Body"?1:part.part=="Dress"?2:3);
        if(part.part=="Dress")material.EnableKeyword("_BACK_FACE");
        else material.DisableKeyword("_BACK_FACE");
        if(material.HasProperty("_OutlineCorrectionWidth"))material.SetFloat("_OutlineCorrectionWidth",1);
        if(material.HasProperty("_LightIntensity"))material.SetFloat("_LightIntensity",.75f);
        string path=Generated+material.name+".mat";
        var old=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(old){EditorUtility.CopySerialized(material,old);UnityEngine.Object.DestroyImmediate(material);material=old;EditorUtility.SetDirty(material);}
        else AssetDatabase.CreateAsset(material,path);
        Debug.Log("YAE_MATERIAL "+part.part+" "+material.shader.name+" diffuse="+material.GetTexture("_MainTex").name+" lightmap="+material.GetTexture("_LightMapTex").name);
        return material;
    }

    static int LegSide(string name)
    {
        bool leg=name.Contains("Thigh")||name.Contains("Calf")||name.Contains("Foot")||name.Contains("Toe")||name.Contains("LegTwist")||name.Contains("Knee");
        if(!leg)return 0;
        return name.Contains(" L ")?-1:name.Contains(" R ")?1:0;
    }
    internal static void SmoothedOutline(Mesh mesh)
    {
        var pos=mesh.vertices;var normal=mesh.normals;
        Require(normal.Length==pos.Length,"Source normals missing "+mesh.name);
        var groups=new Dictionary<Vector3Int,Vector3>();
        var keys=new Vector3Int[pos.Length];float units=100000f/Mathf.Max(.1f,mesh.bounds.size.magnitude);
        for(int i=0;i<pos.Length;i++)
        {
            var v=pos[i]*units;var k=new Vector3Int(Mathf.RoundToInt(v.x),Mathf.RoundToInt(v.y),Mathf.RoundToInt(v.z));
            keys[i]=k;groups.TryGetValue(k,out var sum);groups[k]=sum+normal[i];
        }
        var tangent=new Vector4[pos.Length];
        for(int i=0;i<pos.Length;i++)
        {
            var n=groups[keys[i]];
            n=n.sqrMagnitude>.00001f?n.normalized:normal[i].normalized;
            tangent[i]=new Vector4(n.x,n.y,n.z,1);
        }
        mesh.tangents=tangent;
    }

    // The authored fringe shares the head joint. Split only that influence in
    // the hair submesh, retaining the original binding of the side locks.
    static void BindFringe(SkinnedMeshRenderer renderer, Mesh mesh, int hair)
    {
        var bones=renderer.bones.ToList();
        var poses=mesh.bindposes.ToList();
        int index=bones.FindIndex(b=>b && b.name=="Bip001 Head");
        Require(hair>=0 && index>=0,"Hair submesh/head not found");
        var head=bones[index];
        var bind=head.localToWorldMatrix*poses[index];
        int first=bones.Count;
        for(int side=-1;side<=1;side++)
        {
            var joint=new GameObject("+Fringe "+(side<0?"L":side>0?"R":"CF")+" A51").transform;
            joint.SetParent(head,false);
            joint.position=head.position+new Vector3(.062f*side,.171f,.078f);
            bones.Add(joint);
            poses.Add(joint.worldToLocalMatrix*bind);
        }
        var weights=mesh.boneWeights;
        var vertices=mesh.vertices;
        var count=new int[3];
        foreach(int i in mesh.GetTriangles(hair).Distinct())
        {
            var w=weights[i];
            if(w.boneIndex0!=index || w.weight2>0)continue;
            var p=bind.MultiplyPoint3x4(vertices[i])-head.position;
            float blend=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.177f,.075f,p.y))
                      *Mathf.SmoothStep(0,1,Mathf.InverseLerp(.024f,.088f,p.z));
            if(blend<.005f)continue;
            int wing=p.x<0?0:2;
            float side=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.012f,.066f,Mathf.Abs(p.x)));
            float amount=w.weight0*blend;
            w.weight0-=amount;
            w.boneIndex2=first+1; w.weight2=amount*(1-side);
            w.boneIndex3=first+wing; w.weight3=amount*side;
            if(w.weight2>.05f)count[1]++;
            if(w.weight3>.05f)count[wing]++;
            // Unity expects descending influence order, including on Bone2 devices.
            void Sort(ref int a,ref float av,ref int b,ref float bv)
            {
                if(av>=bv)return;
                int j=a;a=b;b=j;
                float k=av;av=bv;bv=k;
            }
            int a=w.boneIndex0,b=w.boneIndex1,c=w.boneIndex2,d=w.boneIndex3;
            float x=w.weight0,y=w.weight1,z=w.weight2,t=w.weight3;
            Sort(ref a,ref x,ref b,ref y);Sort(ref c,ref z,ref d,ref t);
            Sort(ref a,ref x,ref c,ref z);Sort(ref b,ref y,ref d,ref t);Sort(ref b,ref y,ref c,ref z);
            weights[i]=new BoneWeight{boneIndex0=a,weight0=x,boneIndex1=b,weight1=y,boneIndex2=c,weight2=z,boneIndex3=d,weight3=t};
        }
        Require(count.All(n=>n>15),"Missing fringe coverage "+string.Join(",",count));
        mesh.bindposes=poses.ToArray();
        mesh.boneWeights=weights;
        renderer.bones=bones.ToArray();
        Debug.Log("YAE_FRINGE coverage="+string.Join(",",count));
    }

    static Mesh SaveMesh(Mesh mesh,string name)
    {
        string path=Generated+name+".asset";
        var old=AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if(old){EditorUtility.CopySerialized(mesh,old);EditorUtility.SetDirty(old);UnityEngine.Object.DestroyImmediate(mesh);return old;}
        AssetDatabase.CreateAsset(mesh,path);return mesh;
    }

    [MenuItem("Tools/Silk and Shade/Bake local Yae Miko")]
    public static void Run()
    {
        Directory.CreateDirectory(Generated);Directory.CreateDirectory(Path.GetDirectoryName(Prefab));
        AssetDatabase.Refresh();
        foreach(var path in new[]{ Root+"Textures/Face_LightMap.png",
            "Assets/AssetsRaw/StarRail/CommonRaw/Actor/HuangQuan/Tex/Face/_FaceMap.tga",
            "Assets/AssetsRaw/StarRail/CommonRaw/Actor/JinLiu/Tex/Face/FaceMap.tga" })
        {
            var map = AssetImporter.GetAtPath(path) as TextureImporter;
            if (map && (map.sRGBTexture || map.mipmapEnabled))
            {
                map.sRGBTexture=false;
                map.mipmapEnabled=false;
                map.SaveAndReimport();
            }
        }
        var importer=AssetImporter.GetAtPath(Root+"YaeMiko.fbx") as ModelImporter;
        Require(importer,"FBX importer missing");
        if(Mathf.Abs(importer.globalScale-100f)>.01f)
        {
            // The downloaded FBX imports at 1/100 scale.
            importer.globalScale=100f;importer.SaveAndReimport();
        }
        var source=AssetDatabase.LoadAssetAtPath<GameObject>(Root+"YaeMiko.fbx");
        var bodyShader=Shader.Find("Silk/ToonBody");
        var faceShader=Shader.Find("Silk/ToonFace");
        Require(source&&bodyShader&&faceShader,"Source model or project shader missing");
        Require(!ShaderUtil.ShaderHasError(bodyShader)&&!ShaderUtil.ShaderHasError(faceShader),"Yae shader has compilation errors");
        var config=JsonUtility.FromJson<Parameters>(File.ReadAllText(Root+"MaterialParams.json"));
        var materials=config.parts.ToDictionary(p=>p.part,p=>MaterialFor(p,bodyShader,faceShader));

        var root=new GameObject("YaeMiko");
        var model=UnityEngine.Object.Instantiate(source,root.transform,false);
        model.name="AuthoredRig";
        Texture2D diffuse=null,lightmap=null;
        try
        {
            foreach(var component in model.GetComponentsInChildren<Animator>(true))component.enabled=false;
            foreach(var effect in model.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r=>r.name=="EffectMesh"))
                effect.gameObject.SetActive(false);
            var renderers=model.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r=>r.gameObject.activeSelf).ToArray();
            var body=renderers.Single(r=>r.name=="Body");
            var bounds=renderers[0].bounds;
            foreach(var r in renderers)bounds.Encapsulate(r.bounds);
            Require(bounds.size.y>1.2f&&bounds.size.y<2.3f,"Unexpected normalized character height "+bounds.size.y);
            model.transform.localPosition-=Vector3.up*bounds.min.y;
            float height=bounds.size.y;
            diffuse=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
            lightmap=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
            diffuse.LoadImage(File.ReadAllBytes(Root+"Textures/Body_Diffuse.png"));
            lightmap.LoadImage(File.ReadAllBytes(Root+"Textures/Body_LightMap.png"));

            int legCount=0,sourceSkinCount=0;var skinBands=new int[5];
            foreach(var renderer in renderers)
            {
                var mesh=UnityEngine.Object.Instantiate(renderer.sharedMesh);
                mesh.name="Yae_"+renderer.name;
                var sourceNames=renderer.sharedMaterials.Select(m=>m?m.name:"").ToArray();
                var bound=sourceNames.Select(n=>materials[n.EndsWith("_Hair")?"Hair":n.EndsWith("_Body")?"Body":n.EndsWith("_Dress")?"Dress":"Face"]).ToArray();
                renderer.sharedMaterials=bound;
                SmoothedOutline(mesh);
                if(renderer==body)
                {
                    int sub=Array.FindIndex(sourceNames,n=>n.EndsWith("_Body"));
                    Require(sub>=0&&mesh.boneWeights.Length==mesh.vertexCount,"Original body skinning is incomplete");
                    var allowed=new bool[mesh.vertexCount];foreach(int i in mesh.GetIndices(sub))allowed[i]=true;
                    // Express the bind mesh in the same units as the shared knee
                    // and cuff chart. Invert the scale in every bindpose so the
                    // skinned vertices, bones and original proportions stay put.
                    const float scale=.855f;
                    var vertices=mesh.vertices;
                    for(int i=0;i<vertices.Length;i++) vertices[i]*=scale;
                    mesh.vertices=vertices;
                    var inverse=Matrix4x4.Scale(Vector3.one/scale);
                    mesh.bindposes=mesh.bindposes.Select(m=>m*inverse).ToArray();
                    var weights=mesh.boneWeights;var chart=new List<Vector4>(mesh.vertexCount);
                    var sides=renderer.bones.Select(b=>b?LegSide(b.name):0).ToArray();
                    var uv=mesh.uv;
                    for(int i=0;i<mesh.vertexCount;i++)
                    {
                        var p=vertices[i];
                        float left=0,right=0;var w=weights[i];
                        void Add(int index,float value)
                        {
                            if(index<0||index>=sides.Length)return;
                            if(sides[index]<0)left+=value;else if(sides[index]>0)right+=value;
                        }
                        Add(w.boneIndex0,w.weight0);Add(w.boneIndex1,w.weight1);Add(w.boneIndex2,w.weight2);Add(w.boneIndex3,w.weight3);
                        // The shoe, metal bands and several disconnected toe islands
                        // share the same slot and foot bones. Use the authored skin
                        // band here as well as for per-pixel shading and picking.
                        bool leg=allowed[i] && p.y<.831f && Mathf.Max(left,right)>.30f;
                        if(leg && p.y<.14f)
                            leg=lightmap.GetPixelBilinear(uv[i].x,uv[i].y).a>=.8f;
                        chart.Add(leg ? new Vector4(p.x,p.y,p.z,Mathf.Sign(p.x)) : Vector4.zero);
                        if(leg)
                        {
                            legCount++;
                            var color=diffuse.GetPixelBilinear(uv[i].x,uv[i].y);
                            var lm=lightmap.GetPixelBilinear(uv[i].x,uv[i].y);
                            if(color.r>.65f&&color.g>.42f&&color.r>color.b+.012f&&color.r-color.b<.45f)
                            {sourceSkinCount++;skinBands[Mathf.Min(4,Mathf.FloorToInt(lm.a*5))]++;}
                        }
                    }
                    var refined=StockingSubdivision.Create(mesh,chart.ToArray(),sub);
                    UnityEngine.Object.DestroyImmediate(mesh);
                    mesh=refined;
                    mesh.name="Yae_Body";
                    BindFringe(renderer,mesh,Array.FindIndex(sourceNames,n=>n.EndsWith("_Hair")));
                    WriteSurface(mesh,lightmap);
                }
                renderer.sharedMesh=SaveMesh(mesh,mesh.name);
                renderer.quality=SkinQuality.Bone4;
                var local=renderer.localBounds;local.Expand(.08f);renderer.localBounds=local;
            }
            Require(legCount>100&&sourceSkinCount>40,"Leg cloth chart has inadequate source coverage");
            Debug.Log("YAE_CHART legVertices="+legCount+" skinCandidates="+sourceSkinCount+" skinBands="+string.Join(",",skinBands));
            var actor=root.AddComponent<StarRailWardrobeActor>();
            actor.characterId="YaeMiko";
            actor.authoredRig=true;actor.fabricShader=bodyShader;actor.fabricRenderers=new[]{body};
            actor.chest=Bone(model,"Bip001 Spine2");actor.head=Bone(model,"Bip001 Head");
            actor.stockingData=AssetDatabase.LoadAssetAtPath<TextAsset>(Generated+"YaeSurface.bytes");
            actor.stockingSlot=Array.IndexOf(body.sharedMaterials,materials["Body"]);
            Require(actor.stockingData && actor.stockingSlot>=0,"Missing Yae cloth data");
            actor.idleHair=model.GetComponentsInChildren<Transform>(true)
                .Where(t=>t.name.StartsWith("+Hair")&&(t.name.EndsWith("A51")||t.name.EndsWith("A61"))).ToArray();
            root.layer=LayerMask.NameToLayer("Actor");
            foreach(var r in root.GetComponentsInChildren<Renderer>(true))r.gameObject.layer=root.layer;
            var result=PrefabUtility.SaveAsPrefabAsset(root,Prefab);
            Require(result,"Failed to create local character prefab");
            AssetDatabase.SaveAssets();
            Validate();
            var roster=JsonUtility.FromJson<Roster>(File.ReadAllText(LocalCatalog));
            roster.ids=roster.ids.Concat(new[]{"YaeMiko"}).Distinct().ToArray();
            File.WriteAllText(LocalCatalog,JsonUtility.ToJson(roster));
            AssetDatabase.Refresh();
            Debug.Log("YAE_BAKE PASS height="+height+" skinnedRenderers="+renderers.Length+" authoredBones="+body.bones.Length+" hairJoints="+actor.idleHair.Length);
        }
        finally
        {
            if(diffuse)UnityEngine.Object.DestroyImmediate(diffuse);
            if(lightmap)UnityEngine.Object.DestroyImmediate(lightmap);
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    static void WriteSurface(Mesh mesh, Texture2D map)
    {
        var chart=new List<Vector4>(); mesh.GetUVs(2,chart);
        var pixels=map.GetPixels32();
        var bits=new byte[(pixels.Length+7)/8];
        for(int i=0;i<pixels.Length;i++)
            if(pixels[i].a>=204) bits[i>>3]|=(byte)(1<<(i&7));
        string path=Generated+"YaeSurface.bytes";
        var indices=mesh.triangles;
        using(var writer=new BinaryWriter(File.Create(path)))
        {
            writer.Write(StockingSurface.Format);
            writer.Write(map.width);writer.Write(map.height);writer.Write(bits);
            writer.Write(mesh.vertexCount);writer.Write(indices.Length);
            // Outfit picking uses live skin weights rather than fixed triangle labels.
            writer.Write(new byte[indices.Length/3*2]);
            StockingGrid.Bake(writer,1,chart.ToArray(),indices);
        }
        AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
        Debug.Log("YAE_GRID vertices="+mesh.vertexCount+" cloth="+chart.Count(v=>Mathf.Abs(v.w)==1));
    }

    public static void Validate()
    {
        var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
        Require(prefab,"Yae prefab missing");
        var root=UnityEngine.Object.Instantiate(prefab);
        try
        {
            var actor=root.GetComponent<StarRailWardrobeActor>();
            Require(actor&&actor.authoredRig&&actor.head&&actor.chest&&actor.fabricShader,"Authored actor adapter missing");
            var body=actor.fabricRenderers.Single();
            Require(body.bones.Length>=100&&body.sharedMesh.boneWeights.Length==body.sharedMesh.vertexCount,"Original skin weights lost");
            var chart=new List<Vector4>();body.sharedMesh.GetUVs(2,chart);
            Require(chart.Count==body.sharedMesh.vertexCount&&chart.Count(x=>Mathf.Abs(x.w)>.5f)>100,"Fabric chart missing");
            var original=body.sharedMaterials;
            Require(original.Length==3&&original.All(m=>m&&m.shader.name=="Silk/ToonBody"),"Body material not using own Genshin shader");
            Require(root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r=>r.name=="Face").Single().sharedMaterial.shader.name=="Silk/ToonFace","Face shader not retained");
            int index=Array.FindIndex(actor.Styles,s=>s.HasHem);
            Require(index>=0,"Wardrobe presets not loaded");
            var face=root.GetComponentsInChildren<SkinnedMeshRenderer>().Single(r=>r.name=="Face").sharedMaterial;
            Require(face.GetTexture("_FaceMapTex")==Tex("Face_LightMap") && face.GetTexture("_LightMapTex")==Tex("FaceMap"),"Face maps reversed");
            Require(actor.stockingData && original[actor.stockingSlot].GetFloat("_WardrobePart")==1,"Body atlas not bound to stocking solver");
            actor.BindSharedStage();
            var chest=actor.chest.localRotation;var head=actor.head.localRotation;
            for(int i=0;i<20;i++)actor.Tick(.05f);
            Require(Quaternion.Angle(chest,actor.chest.localRotation)>.05f,"Authored rig idle did not move");
            actor.ToggleIdle();
            Require(Quaternion.Angle(chest,actor.chest.localRotation)<.05f&&Quaternion.Angle(head,actor.head.localRotation)<.05f,"Original pose not restored");
            Debug.Log("YAE_VALIDATE PASS bones="+body.bones.Length+" styles="+actor.Styles.Length);
        }
        finally{UnityEngine.Object.DestroyImmediate(root);}
    }
}
