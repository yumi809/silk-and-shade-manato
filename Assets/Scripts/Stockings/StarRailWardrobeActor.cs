using System;
using System.Collections.Generic;
using UnityEngine;

// Preview rig for captured meshes without an authored skeleton.
// Source materials and garment geometry are preserved.
public sealed class StarRailWardrobeActor : MonoBehaviour
{
    public Transform chest, head;
    public SkinnedMeshRenderer[] fabricRenderers;
    public string characterId;
    public Shader fabricShader;
    public bool authoredRig;
    public TextAsset stockingData;
    public int stockingSlot;
    public StockingInteraction Stockings { get; private set; }
    public bool WearingStockings => Stockings != null && StyleIndex >= 0;
    readonly List<Renderer> faceParts = new List<Renderer>();
    MaterialPropertyBlock faceBlock;
    Vector3 headAxis;
    static readonly int Forward = Shader.PropertyToID("_HeadForward");

    internal void AttachStockings(Camera camera, FabricAudio audio)
    {
        if (!stockingData || Stockings != null) return;
        SkinnedMeshRenderer face = null;
        if (authoredRig)
            foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>())
                if (r.name == "Face") { face = r; break; }
        var surface = new StockingSurface(transform, fabricRenderers[0], stockingData, stockingSlot, face);
        var rig = new CharacterDrag(transform, GetComponentsInChildren<Transform>(true), authoredRig ? surface.body : null);
        Stockings = new StockingInteraction(camera, surface, rig, audio);
        SelectStyle(HosieryDefaults.Resolve(Styles, null));
    }


    public void UpdateFace()
    {
        if (faceParts.Count == 0 || !head) return;
        if (faceBlock == null) faceBlock = new MaterialPropertyBlock();
        var forward = head.TransformDirection(headAxis);
        foreach (var face in faceParts)
        {
            face.GetPropertyBlock(faceBlock);
            faceBlock.SetVector(Forward, new Vector4(forward.x,forward.y,forward.z,1));
            face.SetPropertyBlock(faceBlock);
        }
    }
    // StarRailWardrobeBake writes the same normalized height chart for both
    // captured rigs. Legacy prefabs deserialize new float fields as zero.
    const float fabricStart = .16f, thighTop = .44f, fullTop = .54f;
    public Transform[] idleHair;
    Quaternion chestRest, headRest;
    BodiceMotion bodice;
    Quaternion[] hairRest;
    bool restCaptured;
    readonly Dictionary<SkinnedMeshRenderer, Material[]> originals = new Dictionary<SkinnedMeshRenderer, Material[]>();
    readonly Dictionary<SkinnedMeshRenderer, Material[]> fabricMaterials = new Dictionary<SkinnedMeshRenderer, Material[]>();
    public bool Idle { get; private set; } = true;
    public int StyleIndex { get; private set; } = -1;
    public float Gloss { get; private set; } = .45f;
    HosieryStyle[] styles;
    MaterialPropertyBlock block;
    float time;
    Vector2 hems, previousHems, pointerStart;
    Vector4 grip;
    Vector2 gripTarget, gripVelocity;
    float gripSide;
    bool held, heldHem;
    float dragScale;
    StockingSurface.Part[] parts;
    readonly List<Vector4> fabricChart = new List<Vector4>();
    StockingSurface.Hit contact;
    Camera gripCamera;
    float gripDepth;
    internal bool HoldingBodice => bodice?.Held == true;
    internal Vector3 BodiceContact => contact.part.Contact(contact.triangle, contact.bary);

    public HosieryStyle[] Styles
    {
        get
        {
            if (styles == null)
            {
                var collection = Resources.Load<HosieryCollection>("Stockings/Wardrobe");
                styles = collection ? collection.styles : Array.Empty<HosieryStyle>();
            }
            return styles;
        }
    }

    HosieryStyle Current => StyleIndex >= 0 && StyleIndex < Styles.Length ? Styles[StyleIndex] : null;
    float Top => Current != null && Current.HasHem ? thighTop : fullTop;
    float Hem(float side) => Top + (side < 0 ? hems.x : hems.y);

    public void SelectStyle(int index)
    {
        if (index < -1 || index >= Styles.Length) return;
        if (Stockings != null)
        {
            if (index < 0) Stockings.Cancel();
            else
            {
                Stockings.SelectStyle(index);
                Gloss = Stockings.wardrobe.Gloss;
            }
            StyleIndex = index;
            Stockings.SetFabricVisible(WearingStockings);
            return;
        }
        CancelGrip();
        StyleIndex = index;
        if (index >= 0) Gloss = Styles[index].gloss;
        hems = previousHems = Vector2.zero;
        ApplyFabric();
    }

    public void SetGloss(float value)
    {
        if (Stockings != null)
        {
            if (WearingStockings)
            {
                Stockings.wardrobe.SetGloss(value);
                Gloss=Stockings.wardrobe.Gloss;
            }
            return;
        }
        Gloss = Mathf.Clamp01(value);
        ApplyFabric();
    }

    public void BindSharedStage()
    {
        CaptureRest();
        if (!authoredRig && bodice == null)
        {
            bool tall = characterId == "HuangQuan";
            bodice = new BodiceMotion(transform, chest, tall ? 1.24f : 1.20f, tall ? .096f : .080f, tall ? 22 : 25);
            var skins = GetComponentsInChildren<SkinnedMeshRenderer>(true);
            parts = new StockingSurface.Part[skins.Length];
            for (int i = 0; i < skins.Length; i++)
            {
                var skin = skins[i];
                var part = parts[i] = new StockingSurface.Part(null, transform, skin.name, skin);
                if (skin.name == "Body" || skin.name == "Body2") bodice.Bind(part);
            }
            var mesh = fabricRenderers[0].sharedMesh;
            mesh.GetUVs(2, fabricChart);
            if (fabricChart.Count != mesh.vertexCount) throw new InvalidOperationException("Missing fabric chart: " + characterId);
        }
        bodice?.Reset();
        faceParts.Clear();
        if(head) headAxis=head.InverseTransformDirection(transform.forward);
        int actorLayer = LayerMask.NameToLayer("Actor");
        if (actorLayer < 0) throw new InvalidOperationException("Shared Actor layer missing");
        gameObject.layer = actorLayer;
        foreach (var renderer in GetComponentsInChildren<Renderer>(true))
        {
            renderer.gameObject.layer = actorLayer;
            var material = renderer.sharedMaterial;
            if (material && material.HasProperty(Forward)) faceParts.Add(renderer);
        }
        if (!authoredRig) SetLookStrength(1f);
        UpdateFace();
    }

    // Also used by the deterministic before/after capture tool.
    public void SetLookStrength(float strength)
    {
        var properties = new MaterialPropertyBlock();
        foreach (var renderer in GetComponentsInChildren<Renderer>(true))
            StarRailLookProfile.Apply(renderer, characterId, properties, Mathf.Clamp01(strength));
    }

    void ApplyFabric()
    {
        if (stockingData) return;
        if (block == null) block = new MaterialPropertyBlock();
        var style = Current;
        foreach (var renderer in fabricRenderers)
        {
            if (!renderer) continue;
            if (!originals.TryGetValue(renderer, out var source))
            {
                source = renderer.sharedMaterials;
                originals.Add(renderer, source);
            }
            if (style == null)
            {
                renderer.sharedMaterials = source;
                renderer.GetPropertyBlock(block);
                block.SetVector("_SRFabricParams", Vector4.zero);
                renderer.SetPropertyBlock(block);
                block.Clear();
                continue;
            }
            if (!fabricMaterials.TryGetValue(renderer, out var variants))
            {
                variants = new Material[source.Length];
                for (int i = 0; i < source.Length; i++)
                    variants[i] = authoredRig ? new Material(source[i]) : new Material(source[i]) { shader = fabricShader };
                fabricMaterials.Add(renderer, variants);
            }
            renderer.sharedMaterials = variants;
            renderer.GetPropertyBlock(block);
            block.SetVector("_SRFabricParams", style == null ? Vector4.zero :
                new Vector4(1, (int)style.pattern, style.density, Gloss));
            block.SetColor("_SRFabricColor", style == null ? Color.white : style.dye);
            block.SetColor("_SRFabricTrim", style == null ? Color.white : style.trim);
            block.SetFloat("_SRFabricTop", Top);
            if(authoredRig) block.SetFloat("_SRFabricStart", fabricStart);
            WriteGrip();
            renderer.SetPropertyBlock(block);
            block.Clear();
        }
    }

    // Use the visible skinned triangle, not a collider frozen at the bind pose.
    // Body2 can be in front of Body, and the hair must occlude both.
    StockingSurface.Hit Pick(Camera camera, Vector2 pixel) => Stockings != null ?
        Stockings.Pick(pixel) : StockingSurface.PickNearest(camera.ScreenPointToRay(pixel), parts);

    internal bool HoverBodice(Camera camera, Vector2 pixel) => bodice.CanGrab(Pick(camera, pixel));

    public bool TryPick(Camera camera, Vector2 pixel, out Vector3 point)
    {
        var hit = Pick(camera, pixel);
        point = hit.world;
        return hit.hit;
    }

    public bool TryBegin(Camera camera, Vector2 pixel)
    {
        var hit = Pick(camera, pixel);
        if (Stockings != null)
        {
            if (!Stockings.CanGrab(hit)) return false;
            Stockings.Begin(hit,pixel);
            return true;
        }
        if (!hit.hit) return false;
        var point = hit.world;
        if (bodice.TryBegin(hit))
        {
            contact = hit;
            gripCamera = camera;
            gripDepth = camera.WorldToScreenPoint(point).z;
            return true;
        }
        if (Current == null || hit.part.renderer != fabricRenderers[0]) return false;
        int t = hit.triangle;
        var ids = hit.part.triangles;
        var chart = fabricChart[ids[t]] * hit.bary.x + fabricChart[ids[t+1]] * hit.bary.y
                  + fabricChart[ids[t+2]] * hit.bary.z;
        float side = chart.w < 0 ? -1 : 1;
        float top = Hem(side);
        if (Mathf.Abs(chart.w) < .5f || chart.y < fabricStart || chart.y > top + .015f) return false;
        held = true;
        heldHem = Current.HasHem && Mathf.Abs(chart.y - top) < .035f;
        previousHems = hems;
        pointerStart = pixel;
        gripTarget = gripVelocity = Vector2.zero;
        grip = new Vector4(chart.x, chart.y, 0, 0);
        gripSide = side;
        float depth = Mathf.Max(.2f, Vector3.Dot(point - camera.transform.position, camera.transform.forward));
        float vertical = camera.orthographic ? 2 * camera.orthographicSize : 2 * depth * Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * .5f);
        dragScale = vertical / Mathf.Max(1, camera.pixelHeight) / Mathf.Max(.1f, transform.lossyScale.y * 1.64f);
        return true;
    }

    public void Drag(Vector2 pixel, bool pressed)
    {
        if (Stockings != null) { Stockings.Drag(pixel,pressed); return; }
        if (HoldingBodice)
        {
            if (!pressed) bodice.Release();
            else bodice.Drag(gripCamera.ScreenToWorldPoint(new Vector3(pixel.x, pixel.y, gripDepth)) - contact.world);
            return;
        }
        if (!held) return;
        if (!pressed)
        {
            held = false;
            gripTarget = Vector2.zero;
            if (heldHem) CancelGrip();
            return;
        }
        Vector2 delta = (pixel - pointerStart) * dragScale;
        if (heldHem)
        {
            float offset = Mathf.Clamp((gripSide < 0 ? previousHems.x : previousHems.y) + delta.y, fabricStart + .03f - Top, 0);
            if (gripSide < 0) hems.x = offset;
            else hems.y = offset;
            ApplyGrip();
            return;
        }
        // Limit radial displacement smoothly, including on diagonal drags.
        delta.x *= .6f;
        gripTarget = delta / Mathf.Sqrt(1 + delta.sqrMagnitude / (.08f * .08f));
    }

    void ApplyGrip()
    {
        foreach (var renderer in fabricRenderers)
        {
            if (!renderer) continue;
            renderer.GetPropertyBlock(block);
            WriteGrip();
            renderer.SetPropertyBlock(block);
            block.Clear();
        }
    }

    void WriteGrip()
    {
        block.SetVector("_SRFabricHems", new Vector4(hems.x, hems.y, gripSide, 0));
        block.SetVector("_SRFabricGrip", grip);
    }

    void TickGrip(float dt)
    {
        if (gripSide == 0 || heldHem || dt <= 0) return;
        // Analytic damped spring. Preserve velocity across release and
        // direction changes, even with irregular desktop frame times.
        float decay = held ? 33 : 18;
        float frequency = held ? 19 : 21;
        float envelope = Mathf.Exp(-decay * dt);
        float cosine = Mathf.Cos(frequency * dt);
        float sine = Mathf.Sin(frequency * dt) / frequency;
        var error = new Vector2(grip.z, grip.w) - gripTarget;
        var travel = gripTarget + envelope * ((cosine + decay * sine) * error + sine * gripVelocity);
        gripVelocity = envelope * ((cosine - decay * sine) * gripVelocity
                     - (frequency * frequency + decay * decay) * sine * error);
        if ((travel - gripTarget).sqrMagnitude < 1e-9f && gripVelocity.sqrMagnitude < 1e-6f)
        {
            travel = gripTarget;
            gripVelocity = Vector2.zero;
            if (!held) { gripSide = 0; grip = Vector4.zero; }
            else if (grip.z == travel.x && grip.w == travel.y) return;
        }
        grip.z = travel.x;
        grip.w = travel.y;
        ApplyGrip();
    }

    public void CancelGrip()
    {
        if (Stockings != null) { Stockings.Cancel(); return; }
        bodice?.Reset();
        held = heldHem = false;
        gripTarget = gripVelocity = Vector2.zero;
        grip = Vector4.zero;
        gripSide = 0;
        ApplyFabric();
    }

    public void ResetFabric()
    {
        if (Stockings != null) { if (WearingStockings) Stockings.Repair(); else Stockings.Cancel(); return; }
        hems = previousHems = Vector2.zero;
        CancelGrip();
    }

    public void UndoHem()
    {
        if (Stockings != null) { if (WearingStockings) Stockings.Undo(); else Stockings.Cancel(); return; }
        hems = previousHems;
        CancelGrip();
    }

    public void ToggleIdle()
    {
        Stockings?.body.BeforeAnimation();
        bodice?.Reset();
        Stockings?.body.Bodice?.Reset();
        Idle = !Idle;
        if (!Idle) ApplyPose(0, 0);
    }

    void CaptureRest()
    {
        if(restCaptured) return;
        restCaptured=true;
        chestRest=authoredRig && chest ? chest.localRotation : Quaternion.identity;
        headRest=authoredRig && head ? head.localRotation : Quaternion.identity;
        if(idleHair!=null)
        {
            hairRest=new Quaternion[idleHair.Length];
            for(int i=0;i<idleHair.Length;i++)hairRest[i]=idleHair[i]?idleHair[i].localRotation:Quaternion.identity;
        }
    }

    void ApplyPose(float breathe, float sway)
    {
        CaptureRest();
        if (chest) chest.localRotation = chestRest * Quaternion.Euler(breathe, sway, sway * .3f);
        if (head) head.localRotation = headRest * Quaternion.Euler(-breathe * .45f, -sway * .65f, sway * .25f);
        if(authoredRig && idleHair!=null)
            for(int i=0;i<idleHair.Length;i++)
                if(idleHair[i])idleHair[i].localRotation=hairRest[i]*Quaternion.Euler(.30f*breathe,.28f*sway,.22f*sway);
    }

    void OnDestroy()
    {
        bodice?.Dispose();
        Stockings?.Dispose();
        Stockings=null;
        foreach (var materials in fabricMaterials.Values)
            foreach (var material in materials) if (material) { if (Application.isPlaying) Destroy(material); else DestroyImmediate(material); }
        fabricMaterials.Clear();
    }

    public void Tick(float dt)
    {
        if (Stockings == null) TickGrip(dt);
        Stockings?.body.BeforeAnimation();
        if (Idle)
        {
            time += Mathf.Min(dt, .05f);
            ApplyPose(Mathf.Sin(time * 1.6f) * .8f, Mathf.Sin(time * .78f) * 1.35f);
        }
        bodice?.Tick(dt);
    }
}
