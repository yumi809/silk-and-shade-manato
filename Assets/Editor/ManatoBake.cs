using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Level C adapter for the user's own Manato model, modelled on YaeMikoBake.
// Differences from the Yae path:
//  * the source files may be staged from <repo>/../models/Manato/;
//  * MaterialParams.json and the Dress/MetalMap textures are optional;
//  * leg band limits come from the Bip001 thigh/foot joints, not Yae constants;
//  * the fringe split is attempted and rolled back when the hair does not fit;
//  * covered legs (trousers) only log a warning: the chart is still written so
//    CharacterDrag/OutfitDynamics run, the skin mask keeps hosiery off cloth.
public static class ManatoBake
{
    // The character being baked. Everyone but Manato comes with a hero.json
    // (tools/blender/pmx_to_fbx.py) that lists his material parts.
    static string Id="Manato";
    static string Root=>"Assets/AssetsRaw/"+Id+"/";
    const string LocalCatalog="Assets/AssetsRaw/StarRail/Resources/StarRail/Catalog.json";
    static string Prefab=>Root+"Resources/StarRail/Adapted/"+Id+".prefab";
    static string Generated=>Root+"Generated/";
    static string SurfaceFile=>Generated+Id+"Surface.bytes";
    // Bind mesh scale shared with the knee/cuff chart. Yae uses .855; tune after
    // the first import if the hosiery bands look offset (see MANATO_LEGS log).
    const float BindScale=1f;

    [Serializable] sealed class Parameters {public Part[] parts;}
    [Serializable] sealed class Part {public string part;public Scalar[] floats=new Scalar[0];public Tint[] colors=new Tint[0];}
    [Serializable] sealed class Scalar {public string name;public float value;}
    [Serializable] sealed class Tint {public string name;public Color value;}
    [Serializable] sealed class HeroFile {public HeroPart[] parts;}
    [Serializable] sealed class HeroPart {public string part,diffuse,ramp;public bool coat,face;}
    [Serializable] sealed class Roster {public string[] ids=new string[0];}

    static void Require(bool ok,string detail){if(!ok)throw new InvalidDataException(detail);}
    static Transform Bone(GameObject root,string name)
    {
        var found=root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name==name);
        Require(found,"Missing authored bone "+name);
        return found;
    }
    static Texture2D Tex(string id,bool optional=false)
    {
        var t=AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"Textures/"+id+".png");
        Require(t||optional,"Missing texture "+id);return t;
    }
    static bool HasTex(string id)=>File.Exists(Root+"Textures/"+id+".png");

    // Copies the user's prepared files from models/Manato into AssetsRaw once.
    // Existing AssetsRaw files are never overwritten.
    static void StageFromModels()
    {
        string source=Path.GetFullPath(Path.Combine(Application.dataPath,"..","models",Id));
        string target=Path.GetFullPath(Root);
        if(File.Exists(Path.Combine(target,Id+".fbx")))return;
        Require(File.Exists(Path.Combine(source,Id+".fbx")),
            "Put the prepared "+Id+".fbx (+Textures/, MaterialParams.json) into "+source+" or "+target);
        foreach(var file in Directory.GetFiles(source,"*",SearchOption.AllDirectories))
        {
            string relative=file.Substring(source.Length).TrimStart('\\','/');
            // Only the prepared FBX and its maps; the raw PMX kits stay outside Assets.
            bool wanted=relative==Id+".fbx"||relative==Id+"Layers.fbx"||relative=="layers.txt"||relative=="MaterialParams.json"||relative=="hero.json"||
                relative.StartsWith("Textures"+Path.DirectorySeparatorChar)||relative.StartsWith("Textures/");
            if(!wanted)continue;
            string destination=Path.Combine(target,relative);
            if(File.Exists(destination))continue;
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            File.Copy(file,destination);
        }
        AssetDatabase.Refresh();
        Debug.Log("MANATO_STAGE copied from "+source);
    }

    static Dictionary<string,HeroPart> Hero()
    {
        string path=Root+"hero.json";
        return File.Exists(path)?JsonUtility.FromJson<HeroFile>(File.ReadAllText(path)).parts.ToDictionary(p=>p.part):null;
    }

    static Parameters LoadParameters()
    {
        var hero=Hero();
        if(hero!=null)return new Parameters{parts=hero.Keys.Select(k=>new Part{part=k}).ToArray()};
        var parts=new Dictionary<string,Part>();
        string path=Root+"MaterialParams.json";
        if(File.Exists(path))
            foreach(var p in JsonUtility.FromJson<Parameters>(File.ReadAllText(path)).parts??new Part[0])
                parts[p.part]=p;
        else Debug.LogWarning("MANATO_PARAMS MaterialParams.json missing, using shader defaults");
        // A part exists when its diffuse is staged. Body and Face are mandatory.
        foreach(var key in new[]{"Body","Hair","Dress","Face"})
            if(!parts.ContainsKey(key)&&HasTex(key+"_Diffuse"))parts[key]=new Part{part=key};
        Require(parts.ContainsKey("Body")&&parts.ContainsKey("Face"),"Body and Face textures are required");
        foreach(var key in parts.Keys.ToArray())
            if(!HasTex(key+"_Diffuse")){Debug.LogWarning("MANATO_PARAMS skip "+key+": no diffuse");parts.Remove(key);}
        return new Parameters{parts=parts.Values.ToArray()};
    }

    static Material MaterialFor(Part part,Shader body,Shader face)
    {
        string key=part.part;
        HeroPart info=null;
        Hero()?.TryGetValue(key,out info);
        bool isFace=info!=null?info.face:key=="Face";
        var material=new Material(isFace?face:body){name=Id+"_"+part.part};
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
        material.SetTexture("_MainTex",Tex(info!=null?info.diffuse:key+"_Diffuse"));
        material.SetTexture("_LightMapTex",Tex(isFace ? "FaceMap" : info!=null?"Body_LightMap":key+"_LightMap"));
        var metal=Tex("MetalMap",true);
        if(metal&&material.HasProperty("_MTMap"))material.SetTexture("_MTMap",metal);
        if(!isFace)material.SetTexture("_PackedShadowRampTex",Tex(info!=null?info.ramp:key+"_Ramp"));
        if(isFace)
        {
            // Same convention as Yae: Face_LightMap holds the directional SDF.
            material.SetTexture("_FaceMapTex",Tex("Face_LightMap"));
            material.SetFloat("_FaceMapSoftness",.028f);
            material.SetFloat("_FaceMapRotateOffset",-.055f);
            material.SetVector("_HeadForward",new Vector4(0,0,1,1));
            // Neutral FaceMap: treat the whole face as skin, as bright as the neck.
            material.SetVector("_SkinGain",new Vector4(1.15f,1.18f,1.23f,2));
            // Touches to the irises and lashes at fixed places of Manato's face sheet.
            material.SetFloat("_EyeAtlas",info==null?1:0);
            if(info!=null&&key!="Face")material.SetFloat("_OutlineType",0);
        }
        else material.SetFloat("_WardrobePart",key=="Body"||key.StartsWith("Skin")?1:key.StartsWith("Hair")?3:2);
        // MMD diffuse alpha is opacity, not the miHoYo emission mask (the shader
        // default 2 makes every opaque texel glow and washes the colours out).
        if(!isFace&&material.HasProperty("_MainTexAlphaUse")&&!part.floats.Any(f=>f.name=="_MainTexAlphaUse"))
            material.SetFloat("_MainTexAlphaUse",1);
        // The shader's material 2-5 outline colours are Genshin reds; MMD kits
        // carry no per-material outline, so use one dark ink for every slot.
        if(!isFace&&!part.colors.Any(c=>c.name.StartsWith("_OutlineColor")))
            foreach(var slot in new[]{"_OutlineColor","_OutlineColor2","_OutlineColor3","_OutlineColor4","_OutlineColor5"})
                if(material.HasProperty(slot))material.SetColor(slot,new Color(.10f,.08f,.09f,1));
        // MMD meshes are single-sided cards: the coat tails, collar and hair
        // strands have no inner surface, so culling back faces makes the coat
        // see-through from the front. Draw both sides; the shader shades the
        // inside with the shadow ramp (_BACK_FACE).
        if(!isFace)
        {
            material.EnableKeyword("_BACK_FACE");
            material.SetFloat("_BACK_FACE",1);
            material.SetFloat("_CullMode",(float)UnityEngine.Rendering.CullMode.Off);
        }
        if(material.HasProperty("_OutlineCorrectionWidth"))material.SetFloat("_OutlineCorrectionWidth",1);
        if(material.HasProperty("_LightIntensity"))material.SetFloat("_LightIntensity",.75f);
        string path=Generated+material.name+".mat";
        var old=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(old){EditorUtility.CopySerialized(material,old);UnityEngine.Object.DestroyImmediate(material);material=old;EditorUtility.SetDirty(material);}
        else AssetDatabase.CreateAsset(material,path);
        Debug.Log("MANATO_MATERIAL "+part.part+" "+material.shader.name+" diffuse="+material.GetTexture("_MainTex").name+" lightmap="+material.GetTexture("_LightMapTex").name);
        return material;
    }

    static string PartOf(string materialName,Dictionary<string,Material> materials)
    {
        string own=materialName.Substring(materialName.LastIndexOf('_')+1);
        if(materials.ContainsKey(own))return own;
        string key=materialName.EndsWith("_Hair")?"Hair":materialName.EndsWith("_Body")?"Body":materialName.EndsWith("_Dress")?"Dress":"Face";
        // Without a staged Dress/Hair atlas the slot falls back to the body atlas.
        return materials.ContainsKey(key)?key:"Body";
    }

    static int LegSide(string name)
    {
        bool leg=name.Contains("Thigh")||name.Contains("Calf")||name.Contains("Foot")||name.Contains("Toe")||name.Contains("LegTwist")||name.Contains("Knee");
        if(!leg)return 0;
        return name.Contains(" L ")?-1:name.Contains(" R ")?1:0;
    }

    // Same split as YaeMikoBake.BindFringe, but nothing is applied unless every
    // wing receives enough vertices; skipped entirely if the rig has +Fringe.
    static bool TryBindFringe(SkinnedMeshRenderer renderer, Mesh mesh, int hair)
    {
        if(hair<0){Debug.Log("MANATO_FRINGE skipped: no hair submesh");return false;}
        if(renderer.bones.Any(b=>b&&b.name.StartsWith("+Fringe"))){Debug.Log("MANATO_FRINGE authored fringe joints kept");return false;}
        var bones=renderer.bones.ToList();
        var poses=mesh.bindposes.ToList();
        int index=bones.FindIndex(b=>b && b.name=="Bip001 Head");
        if(index<0){Debug.LogWarning("MANATO_FRINGE skipped: Bip001 Head not in Body bones");return false;}
        var head=bones[index];
        var bind=head.localToWorldMatrix*poses[index];
        int first=bones.Count;
        var joints=new List<Transform>();
        for(int side=-1;side<=1;side++)
        {
            var joint=new GameObject("+Fringe "+(side<0?"L":side>0?"R":"CF")+" A51").transform;
            joint.SetParent(head,false);
            joint.position=head.position+new Vector3(.062f*side,.171f,.078f);
            joints.Add(joint);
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
        if(!count.All(n=>n>15))
        {
            foreach(var j in joints)UnityEngine.Object.DestroyImmediate(j.gameObject);
            Debug.LogWarning("MANATO_FRINGE skipped: coverage "+string.Join(",",count));
            return false;
        }
        mesh.bindposes=poses.ToArray();
        mesh.boneWeights=weights;
        renderer.bones=bones.ToArray();
        Debug.Log("MANATO_FRINGE coverage="+string.Join(",",count));
        return true;
    }

    static Mesh SaveMesh(Mesh mesh,string name)
    {
        string path=Generated+name+".asset";
        var old=AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if(old){EditorUtility.CopySerialized(mesh,old);EditorUtility.SetDirty(old);UnityEngine.Object.DestroyImmediate(mesh);return old;}
        AssetDatabase.CreateAsset(mesh,path);return mesh;
    }

    [MenuItem("Tools/Silk and Shade/Bake local characters")]
    static void BakeAll()
    {
        if (!UnityEditor.SceneManagement.EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        if (!Order.Any(id=>File.Exists("Assets/AssetsRaw/"+id+"/"+id+".fbx")||File.Exists("models/"+id+"/"+id+".fbx")))
            throw new InvalidOperationException("No character model yet: drop a .pmx onto prepare_model.bat first (README.md, step 3)");
        BakeEveryone(true);
        ActorPreviewScene.CaptureMissing();   // ends in the Main scene, where the user presses Play
    }

    public static void Run()=>Bake("Manato");

    // Every character prepared in models/ or already copied to Assets/AssetsRaw.
    public static void BakeEveryone()=>BakeEveryone(false);
    static void BakeEveryone(bool again)
    {
        foreach(var id in Order)
        {
            if(!File.Exists("models/"+id+"/"+id+".fbx"))continue;
            Id=id;
            try{StageFromModels();}finally{Id="Manato";}
        }
        // Newer than the prefab made from it: baked again, the rest is left alone.
        foreach(var id in Order)
        {
            string fbx="Assets/AssetsRaw/"+id+"/"+id+".fbx",made="Assets/AssetsRaw/"+id+"/Resources/StarRail/Adapted/"+id+".prefab";
            if(File.Exists(fbx)&&(again||!File.Exists(made)||File.GetLastWriteTimeUtc(fbx)>File.GetLastWriteTimeUtc(made)))Bake(id);
        }
    }

    // Order of the portraits in the roster.
    public static readonly string[] Order={"Manato","Wriothesley","Alhaitham","Itto","Neuvillette","Zhongli","Childe","Kaveh","Diluc","Flins"};

    public static void Bake(string id)
    {
        Id=id;
        try{Bake();}finally{Id="Manato";}
    }

    static void Bake()
    {
        StageFromModels();
        Directory.CreateDirectory(Generated);Directory.CreateDirectory(Path.GetDirectoryName(Prefab));
        AssetDatabase.Refresh();
        string textureDir = Root + "Textures";
        if (Directory.Exists(textureDir))
        foreach (string file in Directory.GetFiles(textureDir, "*.png"))
        {
            string key = Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
            if (!key.Contains("diffuse") && !key.Contains("albedo") && !key.Contains("face")) continue;
            var tex = AssetImporter.GetAtPath(file.Replace('\\', '/')) as TextureImporter;
            if (!tex) continue;
            tex.textureCompression = TextureImporterCompression.Uncompressed;
            if (!key.Contains("map"))
            {
                tex.mipmapEnabled = true;
                tex.mipMapBias = -.35f;
                tex.filterMode = FilterMode.Trilinear;
                tex.anisoLevel = 8;
            }
            if (AssetDatabase.WriteImportSettingsIfDirty(tex.assetPath)) AssetDatabase.ImportAsset(tex.assetPath);
        }
        foreach(var id in new[]{"Face_LightMap","FaceMap","MetalMap","Body_LightMap","Hair_LightMap","Dress_LightMap"})
        {
            var map=AssetImporter.GetAtPath(Root+"Textures/"+id+".png") as TextureImporter;
            if(map && (map.sRGBTexture || map.mipmapEnabled))
            {
                map.sRGBTexture=false;
                map.mipmapEnabled=false;
                map.SaveAndReimport();
            }
        }
        var importer=AssetImporter.GetAtPath(Root+Id+".fbx") as ModelImporter;
        Require(importer,"FBX importer missing");
        // Blender FBX: no tangents in the file (StockingSubdivision needs them) and
        // a -90° X object rotation that would put height on the mesh's Z axis.
        if(!importer.isReadable||importer.importTangents!=ModelImporterTangents.CalculateMikk||!importer.bakeAxisConversion)
        {
            importer.isReadable=true;
            importer.importTangents=ModelImporterTangents.CalculateMikk;
            importer.bakeAxisConversion=true;
            importer.SaveAndReimport();
        }
        var source=AssetDatabase.LoadAssetAtPath<GameObject>(Root+Id+".fbx");
        var bodyShader=Shader.Find("Silk/ToonBody");
        var faceShader=Shader.Find("Silk/ToonFace");
        Require(source&&bodyShader&&faceShader,"Source model or project shader missing");
        Require(!ShaderUtil.ShaderHasError(bodyShader)&&!ShaderUtil.ShaderHasError(faceShader),"Toon shader has compilation errors");
        // Like Yae, game exports arrive at 1/100 scale; Blender exports at 1.
        {
            var probe=UnityEngine.Object.Instantiate(source);
            var probeRenderers=probe.GetComponentsInChildren<Renderer>(true);
            float probeHeight=probeRenderers.Length>0?probeRenderers.Select(r=>r.bounds).Aggregate((x,y)=>{x.Encapsulate(y);return x;}).size.y:0;
            UnityEngine.Object.DestroyImmediate(probe);
            if(probeHeight>0&&probeHeight<.05f&&Mathf.Abs(importer.globalScale-100f)>.01f)
            {importer.globalScale=100f;importer.SaveAndReimport();source=AssetDatabase.LoadAssetAtPath<GameObject>(Root+Id+".fbx");}
        }
        var config=LoadParameters();
        var materials=config.parts.ToDictionary(p=>p.part,p=>MaterialFor(p,bodyShader,faceShader));

        var root=new GameObject(Id);
        var model=UnityEngine.Object.Instantiate(source,root.transform,false);
        model.name="AuthoredRig";
        Texture2D diffuse=null,lightmap=null;
        try
        {
            foreach(var component in model.GetComponentsInChildren<Animator>(true))component.enabled=false;
            foreach(var effect in model.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r=>r.name=="EffectMesh"))
                effect.gameObject.SetActive(false);
            var renderers=model.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r=>r.gameObject.activeSelf).ToArray();
            var body=renderers.SingleOrDefault(r=>r.name=="Body");
            Require(body,"Exactly one SkinnedMeshRenderer named Body is required");
            Require(renderers.Count(r=>r.name=="Face")==1,"Exactly one SkinnedMeshRenderer named Face is required");
            var bounds=renderers[0].bounds;
            foreach(var r in renderers)bounds.Encapsulate(r.bounds);
            Require(bounds.size.y>1.2f&&bounds.size.y<2.3f,"Unexpected normalized character height "+bounds.size.y);
            model.transform.localPosition-=Vector3.up*bounds.min.y;
            float height=bounds.size.y;
            diffuse=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
            lightmap=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
            diffuse.LoadImage(File.ReadAllBytes(Root+"Textures/"+(Hero()?["Body"].diffuse??"Body_Diffuse")+".png"));
            lightmap.LoadImage(File.ReadAllBytes(Root+"Textures/Body_LightMap.png"));
            // Leg band limits in bind units, from the authored joints.
            float Local(string bone)=>body.transform.InverseTransformPoint(Bone(model,bone).position).y*BindScale;
            float legTop=Mathf.Max(Local("Bip001 L Thigh"),Local("Bip001 R Thigh"))+.03f;
            float footTop=Mathf.Max(Local("Bip001 L Foot"),Local("Bip001 R Foot"))+.05f;
            Debug.Log("MANATO_LEGS legTop="+legTop+" footTop="+footTop+" (Yae constants: .831/.14) bodyMeshBounds="+body.sharedMesh.bounds+
                " bodyRot="+body.transform.localEulerAngles+" bodyScale="+body.transform.lossyScale+" tangents="+body.sharedMesh.tangents.Length);

            int[] coatSlots=new int[0],trouserSlots=new int[0];
            int legCount=0,sourceSkinCount=0,legSlot=-1;var skinBands=new int[5];
            foreach(var renderer in renderers)
            {
                var mesh=UnityEngine.Object.Instantiate(renderer.sharedMesh);
                mesh.name=Id+"_"+renderer.name;
                var sourceNames=renderer.sharedMaterials.Select(m=>m?m.name:"").ToArray();
                Debug.Log("MANATO_SLOTS "+renderer.name+" submeshes="+renderer.sharedMesh.subMeshCount+" names="+string.Join(",",sourceNames));
                // On Body an unsuffixed slot is cloth, not the face atlas.
                renderer.sharedMaterials=sourceNames.Select(n=>
                {
                    string part=PartOf(n,materials);
                    return materials[renderer==body&&part=="Face"?"Body":part];
                }).ToArray();
                YaeMikoBake.SmoothedOutline(mesh);
                if(renderer==body)
                {
                    int sub=Array.FindIndex(sourceNames,n=>n.EndsWith("_Body"));
                    if(sub<0)sub=0;
                    Require(mesh.boneWeights.Length==mesh.vertexCount,"Original body skinning is incomplete");
                    // Male outfits cover the legs: when the skin slot holds no legs,
                    // the fabric chart (hosiery solver, tears) goes on the trousers.
                    int dressSub=Array.FindIndex(sourceNames,n=>n.EndsWith("_Dress"));
                    var vertices=mesh.vertices;
                    for(int i=0;i<vertices.Length;i++) vertices[i]*=BindScale;
                    mesh.vertices=vertices;
                    var inverse=Matrix4x4.Scale(Vector3.one/BindScale);
                    mesh.bindposes=mesh.bindposes.Select(m=>m*inverse).ToArray();
                    var weights=mesh.boneWeights;var chart=new List<Vector4>(mesh.vertexCount);
                    var sides=renderer.bones.Select(b=>b?LegSide(b.name):0).ToArray();
                    var uv=mesh.uv;
                    var allowed=new bool[mesh.vertexCount];
                    foreach(int candidate in dressSub>=0&&dressSub!=sub?new[]{sub,dressSub}:new[]{sub})
                    {
                    sub=candidate;legCount=0;sourceSkinCount=0;skinBands=new int[5];chart.Clear();
                    allowed=new bool[mesh.vertexCount];foreach(int i in mesh.GetIndices(sub))allowed[i]=true;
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
                        bool leg=allowed[i] && p.y<legTop && Mathf.Max(left,right)>.30f;
                        if(leg && p.y<footTop)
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
                    if(legCount>100)break;
                    }
                    legSlot=sub;
                    Debug.Log("MANATO_CHART slot="+sourceNames[sub]);
                    // MMD kits carry no UV2 or vertex colour. Neutral ToonBody values:
                    // r=1 no painted AO, g=.5 default ramp width, b/a=0 no stocking strain.
                    if(mesh.uv2.Length!=mesh.vertexCount)mesh.uv2=new Vector2[mesh.vertexCount];
                    if(mesh.colors32.Length!=mesh.vertexCount)
                        mesh.colors32=Enumerable.Repeat(new Color32(255,128,0,0),mesh.vertexCount).ToArray();
                    // Covered legs show no hosiery: keep the authored mesh. The fine
                    // fabric grid (x6 triangles) is skinned on the CPU in WebGL.
                    bool bareLegs=Hero()==null&&sourceSkinCount>40;
                    var refined=StockingSubdivision.Create(mesh,chart.ToArray(),sub,refine:bareLegs);
                    Debug.Log("MANATO_MESH refined="+bareLegs+" vertices="+refined.vertexCount+" triangles="+refined.triangles.Length/3);
                    UnityEngine.Object.DestroyImmediate(mesh);
                    mesh=refined;
                    mesh.name=Id+"_Body";
                    TryBindFringe(renderer,mesh,Array.FindIndex(sourceNames,n=>n.EndsWith("_Hair")));
                    SplitLayers(renderer,mesh,ref legSlot,out coatSlots,out trouserSlots);
                    WriteSurface(mesh,lightmap);
                }
                renderer.sharedMesh=SaveMesh(mesh,mesh.name);
                renderer.quality=SkinQuality.Bone4;
                var local=renderer.localBounds;local.Expand(.08f);renderer.localBounds=local;
            }
            Require(legCount>100,"Leg chart empty: check Bip001 L/R Thigh/Calf/Foot weights on Body ("+legCount+")");
            if(sourceSkinCount<=40)
                Debug.LogWarning("MANATO_CHART legs are covered (skin="+sourceSkinCount+"): hosiery and tears stay hidden, outfit physics still works");
            Debug.Log("MANATO_CHART legVertices="+legCount+" skinCandidates="+sourceSkinCount+" skinBands="+string.Join(",",skinBands));
            AddLayers(root,model,body,materials,coatSlots,trouserSlots);
            var hero=Hero();
            if(hero!=null&&!HasLayers&&hero.Values.Any(p=>p.coat))
            {
                // Finished clothes under the coat: it is simply a set of submeshes.
                var outfit=root.AddComponent<ActorOutfit>();
                outfit.body=body;
                outfit.coatSlots=Enumerable.Range(0,body.sharedMaterials.Length).Where(i=>hero.Values.Any(p=>p.coat&&body.sharedMaterials[i]==materials[p.part])).ToArray();
                Debug.Log("MANATO_COAT slots="+string.Join(",",outfit.coatSlots));
            }
            var actor=root.AddComponent<StarRailWardrobeActor>();
            actor.characterId=Id;
            actor.authoredRig=true;actor.fabricShader=bodyShader;actor.fabricRenderers=new[]{body};
            actor.chest=Bone(model,"Bip001 Spine2");actor.head=Bone(model,"Bip001 Head");
            actor.stockingData=AssetDatabase.LoadAssetAtPath<TextAsset>(SurfaceFile);
            actor.stockingSlot=legSlot;
            Require(actor.stockingData && actor.stockingSlot>=0,"Missing Manato cloth data");
            actor.idleHair=model.GetComponentsInChildren<Transform>(true)
                .Where(t=>t.name.StartsWith("+Hair")&&(t.name.EndsWith("A51")||t.name.EndsWith("A61"))).ToArray();
            if(actor.idleHair.Length==0)Debug.LogWarning("MANATO_HAIR no +Hair…A51/A61 tips: idle hair sway disabled");
            int actorLayer=LayerMask.NameToLayer("Actor");
            Require(actorLayer>=0,"Add the Actor layer in Project Settings → Tags and Layers");
            root.layer=actorLayer;
            foreach(var r in root.GetComponentsInChildren<Renderer>(true))r.gameObject.layer=root.layer;
            var result=PrefabUtility.SaveAsPrefabAsset(root,Prefab);
            Require(result,"Failed to create local character prefab");
            AssetDatabase.SaveAssets();
            Validate();
            Directory.CreateDirectory(Path.GetDirectoryName(LocalCatalog));
            var roster=File.Exists(LocalCatalog)?JsonUtility.FromJson<Roster>(File.ReadAllText(LocalCatalog)):new Roster();
            roster.ids=(roster.ids??new string[0]).Concat(new[]{Id}).Distinct().OrderBy(i=>{int k=Array.IndexOf(Order,i);return k<0?99:k;}).ToArray();
            File.WriteAllText(LocalCatalog,JsonUtility.ToJson(roster));
            AssetDatabase.Refresh();
            Debug.Log("MANATO_BAKE PASS height="+height+" skinnedRenderers="+renderers.Length+" authoredBones="+body.bones.Length+" hairJoints="+actor.idleHair.Length);
        }
        finally
        {
            if(diffuse)UnityEngine.Object.DestroyImmediate(diffuse);
            if(lightmap)UnityEngine.Object.DestroyImmediate(lightmap);
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    // ManatoLayers.fbx and layers.txt come from tools/blender/manato_layers.py.
    static bool HasLayers=>File.Exists(Root+Id+"Layers.fbx")&&File.Exists(Root+"layers.txt");

    // Moves the coat and the trousers into submeshes of their own, so that a
    // layer can be hidden without touching vertices or skinning.
    static void SplitLayers(SkinnedMeshRenderer renderer,Mesh mesh,ref int legSlot,out int[] coat,out int[] trousers)
    {
        coat=new int[0];trousers=new int[0];
        if(!HasLayers)return;
        var marks=new Dictionary<Vector2Int,List<float[]>>();
        const float cell=1/400f;
        var inv=System.Globalization.CultureInfo.InvariantCulture;
        int total=0;
        foreach(var line in File.ReadAllLines(Root+"layers.txt"))
        {
            // layer, material, u, v, x, y, z (Blender axes: z is up)
            var f=line.Split(' ').Select(t=>float.Parse(t,inv)).ToArray();
            if(f.Length<7)continue;
            var key=new Vector2Int(Mathf.FloorToInt(f[2]/cell),Mathf.FloorToInt(f[3]/cell));
            if(!marks.TryGetValue(key,out var list))marks[key]=list=new List<float[]>();
            list.Add(f);total++;
        }
        var toWorld=renderer.transform.localToWorldMatrix;
        float floor=renderer.transform.root.InverseTransformPoint(renderer.rootBone?renderer.rootBone.root.position:Vector3.zero).y;
        var position=mesh.vertices.Select(v=>toWorld.MultiplyPoint3x4(v)).ToArray();
        float lift=renderer.transform.root.GetChild(0).localPosition.y+floor;
        var uv=mesh.uv;
        int slots=mesh.subMeshCount,found=0;
        var keep=new List<int>[slots];var parts=new[]{new SortedDictionary<int,List<int>>(),new SortedDictionary<int,List<int>>()};
        for(int s=0;s<slots;s++)
        {
            keep[s]=new List<int>();
            var index=mesh.GetIndices(s);
            for(int i=0;i<index.Length;i+=3)
            {
                Vector2 t=(uv[index[i]]+uv[index[i+1]]+uv[index[i+2]])/3;
                Vector3 p=(position[index[i]]+position[index[i+1]]+position[index[i+2]])/3;
                p.y-=lift;
                int layer=0;
                int cx=Mathf.FloorToInt(t.x/cell),cy=Mathf.FloorToInt(t.y/cell);
                for(int dx=-1;dx<=1&&layer==0;dx++)for(int dy=-1;dy<=1&&layer==0;dy++)
                    if(marks.TryGetValue(new Vector2Int(cx+dx,cy+dy),out var list))
                        foreach(var f in list)
                            if(Mathf.Abs(f[2]-t.x)<4e-4f&&Mathf.Abs(f[3]-t.y)<4e-4f&&Mathf.Abs(f[6]-p.y)<.003f&&Mathf.Abs(Mathf.Abs(f[4])-Mathf.Abs(p.x))<.003f)
                            {layer=(int)f[0];break;}
                var target=keep[s];
                if(layer>0)
                {
                    found++;
                    if(!parts[layer-1].TryGetValue(s,out target))parts[layer-1][s]=target=new List<int>();
                }
                target.Add(index[i]);target.Add(index[i+1]);target.Add(index[i+2]);
            }
        }
        Debug.Log("MANATO_LAYERS marked="+total+" found="+found+" lift="+lift);
        Require(found>total*.97f,"Clothing layers do not match the model: "+found+"/"+total);
        var materials=renderer.sharedMaterials.ToList();
        var lists=keep.ToList();
        var result=new[]{new List<int>(),new List<int>()};
        int newLegs=legSlot;
        for(int k=0;k<2;k++)
            foreach(var pair in parts[k])
            {
                if(k==1&&pair.Key==legSlot)newLegs=lists.Count;
                result[k].Add(lists.Count);
                lists.Add(pair.Value);
                materials.Add(materials[pair.Key]);
            }
        legSlot=newLegs;
        mesh.subMeshCount=lists.Count;
        for(int s=0;s<lists.Count;s++)mesh.SetIndices(lists[s],MeshTopology.Triangles,s,false);
        renderer.sharedMaterials=materials.ToArray();
        coat=result[0].ToArray();trousers=result[1].ToArray();
    }

    // The parts seen once a layer is off, skinned to the bones of the model itself.
    static void AddLayers(GameObject root,GameObject model,SkinnedMeshRenderer body,Dictionary<string,Material> materials,int[] coat,int[] trousers)
    {
        if(!HasLayers)return;
        string file=Root+Id+"Layers.fbx";
        var importer=(ModelImporter)AssetImporter.GetAtPath(file);
        var main=(ModelImporter)AssetImporter.GetAtPath(Root+Id+".fbx");
        if(!importer.isReadable||importer.materialImportMode!=ModelImporterMaterialImportMode.None||importer.globalScale!=main.globalScale||importer.useFileScale!=main.useFileScale)
        {
            importer.isReadable=true;importer.materialImportMode=ModelImporterMaterialImportMode.None;
            importer.globalScale=main.globalScale;importer.useFileScale=main.useFileScale;
            importer.importAnimation=false;importer.animationType=ModelImporterAnimationType.None;
            importer.SaveAndReimport();
        }
        var source=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(file),root.transform,false);
        try
        {
            source.transform.localPosition=model.transform.localPosition;
            var bones=new Dictionary<string,Transform>();
            foreach(var t in model.GetComponentsInChildren<Transform>(true))bones[t.name]=t;
            var outfit=root.AddComponent<ActorOutfit>();
            outfit.body=body;outfit.coatSlots=coat;outfit.trouserSlots=trousers;
            SkinnedMeshRenderer Add(string name,Material material)
            {
                var from=source.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(r=>r.name==name);
                var mesh=UnityEngine.Object.Instantiate(from.sharedMesh);
                var go=new GameObject(name);
                go.transform.SetParent(body.transform.parent,false);
                go.transform.localPosition=body.transform.localPosition;go.transform.localRotation=body.transform.localRotation;go.transform.localScale=body.transform.localScale;
                // Into the space of the body mesh, bound to the same rest pose.
                var move=go.transform.worldToLocalMatrix*from.transform.localToWorldMatrix;
                mesh.vertices=mesh.vertices.Select(v=>move.MultiplyPoint3x4(v)).ToArray();
                mesh.normals=mesh.normals.Select(n=>move.MultiplyVector(n).normalized).ToArray();
                if(move.determinant<0)for(int s=0;s<mesh.subMeshCount;s++){var t=mesh.GetIndices(s);Array.Reverse(t);mesh.SetIndices(t,MeshTopology.Triangles,s);}
                var rig=from.bones.Select(b=>{Require(b&&bones.ContainsKey(b.name),"Layer bone missing: "+(b?b.name:"null"));return bones[b.name];}).ToArray();
                mesh.bindposes=rig.Select(b=>b.worldToLocalMatrix*go.transform.localToWorldMatrix).ToArray();
                mesh.RecalculateBounds();mesh.RecalculateTangents();
                YaeMikoBake.SmoothedOutline(mesh);
                mesh.uv2=new Vector2[mesh.vertexCount];
                mesh.SetUVs(2,new Vector4[mesh.vertexCount]);
                mesh.colors32=Enumerable.Repeat(new Color32(255,128,0,0),mesh.vertexCount).ToArray();
                var renderer=go.AddComponent<SkinnedMeshRenderer>();
                renderer.bones=rig;renderer.rootBone=body.rootBone;
                renderer.sharedMesh=SaveMesh(mesh,Id+"_"+name);
                renderer.sharedMaterials=Enumerable.Repeat(material,renderer.sharedMesh.subMeshCount).ToArray();
                renderer.localBounds=body.localBounds;
                renderer.quality=SkinQuality.Bone4;
                renderer.shadowCastingMode=body.shadowCastingMode;renderer.receiveShadows=body.receiveShadows;
                renderer.enabled=false;
                Debug.Log("MANATO_LAYER "+name+" vertices="+renderer.sharedMesh.vertexCount+" bones="+rig.Length+" bounds="+renderer.sharedMesh.bounds);
                return renderer;
            }
            Material Painted(string name)
            {
                string path=Generated+Id+"_"+name+".mat";
                var made=AssetDatabase.LoadAssetAtPath<Material>(path);
                if(!made){made=new Material(materials["Body"]);AssetDatabase.CreateAsset(made,path);}
                made.CopyPropertiesFromMaterial(materials["Body"]);
                made.SetTexture("_MainTex",Tex(name+"_Diffuse"));
                // No outline pass: these meshes carry no outline width, and the shifted
                // shell only shows as black dashes in the creases of the arms.
                made.SetFloat("_OutlineType",0);
                EditorUtility.SetDirty(made);
                return made;
            }
            outfit.torso=Add("Torso",Painted("Torso"));
            outfit.tank=Add("Tank",Painted("Tank"));
            outfit.legs=Add("Legs",Painted("Legs"));
            outfit.trousers=Add("TrousersLow",materials["Dress"]);
            outfit.shorts=Add("Shorts",materials["Dress"]);
        }
        finally{UnityEngine.Object.DestroyImmediate(source);}
    }

    static void WriteSurface(Mesh mesh, Texture2D map)
    {
        var chart=new List<Vector4>(); mesh.GetUVs(2,chart);
        var pixels=map.GetPixels32();
        var bits=new byte[(pixels.Length+7)/8];
        for(int i=0;i<pixels.Length;i++)
            if(pixels[i].a>=204) bits[i>>3]|=(byte)(1<<(i&7));
        var indices=mesh.triangles;
        using(var writer=new BinaryWriter(File.Create(SurfaceFile)))
        {
            writer.Write(StockingSurface.Format);
            writer.Write(map.width);writer.Write(map.height);writer.Write(bits);
            writer.Write(mesh.vertexCount);writer.Write(indices.Length);
            writer.Write(new byte[indices.Length/3*2]);
            StockingGrid.Bake(writer,1,chart.ToArray(),indices);
        }
        AssetDatabase.ImportAsset(SurfaceFile,ImportAssetOptions.ForceSynchronousImport);
        Debug.Log("MANATO_GRID vertices="+mesh.vertexCount+" cloth="+chart.Count(v=>Mathf.Abs(v.w)==1));
    }

    [MenuItem("Tools/Silk and Shade/Validate local Manato")]
    public static void Validate()
    {
        var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
        Require(prefab,"Manato prefab missing");
        var root=UnityEngine.Object.Instantiate(prefab);
        try
        {
            var actor=root.GetComponent<StarRailWardrobeActor>();
            Require(actor&&actor.authoredRig&&actor.head&&actor.chest&&actor.fabricShader,"Authored actor adapter missing");
            var body=actor.fabricRenderers.Single();
            Require(body.bones.Length>=20&&body.sharedMesh.boneWeights.Length==body.sharedMesh.vertexCount,"Original skin weights lost");
            var chart=new List<Vector4>();body.sharedMesh.GetUVs(2,chart);
            Require(chart.Count==body.sharedMesh.vertexCount&&chart.Count(x=>Mathf.Abs(x.w)>.5f)>100,"Fabric chart missing");
            var original=body.sharedMaterials;
            Require(original.Length>=1&&original.Length<=12&&original.All(m=>m&&m.shader.name=="Silk/ToonBody"),"Body materials not on Silk/ToonBody");
            var face=root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(r=>r.name=="Face").sharedMaterials[0];
            Require(face.shader.name=="Silk/ToonFace","Face shader not retained");
            Require(face.GetTexture("_FaceMapTex")==Tex("Face_LightMap") && face.GetTexture("_LightMapTex")==Tex("FaceMap"),"Face maps reversed");
            Require(Array.FindIndex(actor.Styles,s=>s.HasHem)>=0,"Wardrobe presets not loaded");
            Require(actor.stockingData && original[actor.stockingSlot].GetFloat("_WardrobePart")<=2,"Body atlas not bound to stocking solver");
            actor.BindSharedStage();
            var chest=actor.chest.localRotation;var head=actor.head.localRotation;
            for(int i=0;i<20;i++)actor.Tick(.05f);
            Require(Quaternion.Angle(chest,actor.chest.localRotation)>.05f,"Authored rig idle did not move");
            actor.ToggleIdle();
            Require(Quaternion.Angle(chest,actor.chest.localRotation)<.05f&&Quaternion.Angle(head,actor.head.localRotation)<.05f,"Original pose not restored");
            Debug.Log("MANATO_VALIDATE PASS bones="+body.bones.Length+" styles="+actor.Styles.Length);
        }
        finally{UnityEngine.Object.DestroyImmediate(root);}
    }
}
