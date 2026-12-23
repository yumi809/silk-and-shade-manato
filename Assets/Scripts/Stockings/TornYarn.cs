using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Bind each strip to the same triangle as the underlying skin. Only
// topology changes rebuild this mesh. Normal character animation runs on the GPU.
internal sealed class TornYarn : IDisposable
{
    const int StripWidth = 3;
    const float Tau = Mathf.PI * 2;
    readonly StockingSurface surface;
    readonly StockingDamage damage;
    readonly GameObject owner;
    readonly Bounds yarnBounds;
    // Keep each opening independently uploadable. A distant tear follows its
    // bones without rewriting a single vertex while another patch is moving.
    sealed class Piece
    {
        public MeshRenderer renderer;
        public readonly Mesh mesh = new Mesh { name = "Rolled edges and broken yarn", indexFormat = IndexFormat.UInt32 };
        public readonly ClothOffsets offsets = new ClothOffsets();
        public readonly List<Sample> rings = new List<Sample>();
        public readonly HashSet<int> triangles = new HashSet<int>();
        public bool displaced;

        public void Dispose()
        {
            offsets.Dispose();
            renderer.enabled = false;
            UnityEngine.Object.Destroy(renderer.gameObject);
            UnityEngine.Object.Destroy(mesh);
        }
    }

    readonly List<Piece> pieces = new List<Piece>();
    readonly MaterialPropertyBlock timing = new MaterialPropertyBlock();
    Piece current;
    readonly Material material;
    Vector2 hemTops;
    Vector4 hemGrip;
    static readonly int HemGripProperty = Shader.PropertyToID("_HoseHemGrip");

    internal void SetHemGrip(Vector4 grip)
    {
        if (hemGrip.Equals(grip)) return;
        hemGrip = grip;
        material.SetVector(HemGripProperty, grip);
    }

    internal void SetHemCoverage(float top, Vector2 offsets)
    {
        var tops = new Vector2(top + offsets.x, top + offsets.y);
        if (hemTops.Equals(tops)) return;
        hemTops = tops;
        material.SetVector("_YarnHemTop", new Vector4(tops.x, tops.y, top, damage.Style != null && damage.Style.HasHem ? 1 : 0));
    }
    // Match Unity's canonical vertex channel order. Fill one reusable buffer
    // instead of repacking all earlier channels on every SetUVs/SetColors call.
    struct YarnVertex
    {
        public Vector3 position, normal;
        public Vector4 tangent;
        public Color color;
        public Vector4 recoil;
        public Vector2 offsetUV;
        public Vector4 jointIds, jointWeights;
    }
    static readonly VertexAttributeDescriptor[] Layout =
    {
        new VertexAttributeDescriptor(VertexAttribute.Position),
        new VertexAttributeDescriptor(VertexAttribute.Normal),
        new VertexAttributeDescriptor(VertexAttribute.Tangent, VertexAttributeFormat.Float32, 4),
        new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.Float32, 4),
        new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4),
        new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 2),
        new VertexAttributeDescriptor(VertexAttribute.TexCoord2, VertexAttributeFormat.Float32, 4),
        new VertexAttributeDescriptor(VertexAttribute.TexCoord3, VertexAttributeFormat.Float32, 4)
    };
    YarnVertex[] vertices = Array.Empty<YarnVertex>();
    int vertexCount;
    // Only ten bones influence the leg surfaces. Send their transforms once
    // per character, independent of the number of openings.
    const int PaletteSize = 16;
    readonly Matrix4x4[] palette = new Matrix4x4[PaletteSize];
    readonly List<int> joints = new List<int>();
    readonly int[] remap;
    readonly Transform[] bones;

    int Register(int bone, float weight)
    {
        if (weight <= 0) return 0;
        if (remap[bone] != 0) return remap[bone]-1;
        if (joints.Count == PaletteSize)
            throw new InvalidOperationException("Leg rig exceeds the Yarn shader palette.");
        joints.Add(bone);
        remap[bone] = joints.Count;
        return joints.Count-1;
    }

    void UpdatePalette()
    {
        var local = surface.Space.worldToLocalMatrix;
        for (int i=0;i<joints.Count;i++)
        {
            int bone = joints[i];
            palette[i] = local*bones[bone].localToWorldMatrix*surface.poses[bone];
        }
        material.SetMatrixArray("_YarnBones",palette);
    }
    readonly List<int> indices = new List<int>();
    // Horizontal radial rays only intersect triangles spanning their height.
    readonly Dictionary<int,List<int>> bands = new Dictionary<int,List<int>>();
    const int Sectors = 32;
    static int Sector(int band, int column, float side) =>
        (band * Sectors + (column & (Sectors - 1))) * 2 + (side > 0 ? 1 : 0);

    readonly bool[] indexed;
    int nextTile;
    readonly HashSet<int> contactBands = new HashSet<int>();
    // Each texel stores a radial intersection with the actual bind mesh. Four
    // RGBA planes hold its bone influences. Folded yarn can then move across
    // the knee without stretching its old weights or rebuilding its strips.
    const int ChartColumns = 64, ChartRows = 128, ChartPlanes = 5;
    const float ChartBottom = .05f, ChartStepsPerMetre = 160f;
    readonly int chartStride = ChartColumns * ChartRows * 2;
    Color32[] chartData;
    Texture2D legChart;
    int chartRow;

    public void PrepareIdle()
    {
        if (nextTile == indexed.Length)
        {
            if (!legChart && damage.Style != null && damage.Style.HasHem)
            {
                double until = Time.realtimeSinceStartupAsDouble + .0009;
                do BuildChartRow(); while (!legChart && Time.realtimeSinceStartupAsDouble < until);
            }
            return;
        }
        double deadline = Time.realtimeSinceStartupAsDouble + .001;
        do
        {
            int end = Math.Min(nextTile + 64, indexed.Length);
            while (nextTile < end)
            {
                if (!indexed[nextTile]) IndexTriangle(nextTile);
                nextTile++;
            }
        } while (nextTile < indexed.Length && Time.realtimeSinceStartupAsDouble < deadline);
    }

    // In the leg chart the radial origin varies linearly with height. The angular
    // extent of a triangle is bounded by its three rays unless it encloses the axis.
    // Unwrap around the first ray and keep a margin for the barycentric tolerance.
    void IndexTriangle(int tileId)
    {
        indexed[tileId] = true;
        var tile = surface.grid.GetTile(tileId);
        var tri = surface.body.triangles;
        int i = tile.triangle;
        float u = StockingDamage.U(surface.bind[tri[i]]);
        float v = Mathf.Repeat(StockingDamage.U(surface.bind[tri[i+1]]) - u + .5f, 1) - .5f;
        float w = Mathf.Repeat(StockingDamage.U(surface.bind[tri[i+2]]) - u + .5f, 1) - .5f;
        float lo = Mathf.Min(0, Mathf.Min(v,w)), hi = Mathf.Max(0, Mathf.Max(v,w));
        int first = Mathf.FloorToInt((u + lo - .0002f) * Sectors);
        int last = hi - lo >= .5f ? first + Sectors - 1 : Mathf.FloorToInt((u + hi + .0002f) * Sectors);
        int top = Band(tile.bounds.max.y + .0001f);
        for (int b = Band(tile.bounds.min.y - .0001f); b <= top; b++)
            for (int col = first; col <= last; col++)
            {
                int key = Sector(b, col, surface.bind[tri[i]].w);
                if (!bands.TryGetValue(key, out var band))
                    bands.Add(key, band = new List<int>());
                // An early tear may prepare a later tile before idle indexing reaches it.
                if (band.Count == 0 || band[band.Count-1] < i) band.Add(i);
                else band.Insert(~band.BinarySearch(i), i);
            }
    }

    static int Band(float height) => Mathf.FloorToInt(height * 250);
    float originU;
    readonly float[] influences;
    readonly List<Sample> path = new List<Sample>(100);
    readonly List<TearProfile> profiles = new List<TearProfile>();
    readonly List<List<Sample[]>> cached = new List<List<Sample[]>>();
    List<Sample[]> building;
    int revision, previousCount, pendingRevision = -1;
    float age;
    bool moving;
    TearProfile tear;
    bool fresh;
    struct Sample
    {
        public Vector3 point, normal, kick;
        public Vector4 anchor;
        public int triangle, joinTriangle;
        public Vector3 bary, joinBary;
        public float joinWeight;
        public BoneWeight weight;
        public float thickness, light, delay;
        public bool valid, filament, hidden;
        public Vector3 relief;
    }

    public TornYarn(StockingSurface source, StockingDamage holes)
    {
        surface = source;
        indexed = new bool[source.grid.TileCount];
        damage = holes;
        bones = source.body.renderer.bones;
        remap = new int[bones.Length];
        influences = new float[source.poses.Length];
        owner = new GameObject("Torn yarn")
        {
            layer = source.Space.gameObject.layer
        };
        owner.transform.SetParent(source.Space, false);
        yarnBounds = YarnBounds(source.body.renderer);
        material = new Material(Resources.Load<Shader>("Stockings/Yarn"));
#if UNITY_WEBGL && !UNITY_EDITOR
        WarmShader();
#endif
    }

    // SkinnedMeshRenderer stores its culling box in root-bone space. The
    // shader skins the strips in body-local space, as does their MeshRenderer.
    // Refit all corners once, including rigs whose bone axes are rotated.
    static Bounds YarnBounds(SkinnedMeshRenderer skin)
    {
        var box = skin.localBounds;
        var root = skin.rootBone;
        if (!root || root == skin.transform) return box;
        var toBody = skin.transform.worldToLocalMatrix * root.localToWorldMatrix;
        var result = new Bounds(toBody.MultiplyPoint3x4(box.center), Vector3.zero);
        Vector3 lo = box.min, hi = box.max;
        for (int i = 0; i < 8; i++)
            result.Encapsulate(toBody.MultiplyPoint3x4(new Vector3(
                (i & 1) == 0 ? lo.x : hi.x, (i & 2) == 0 ? lo.y : hi.y, (i & 4) == 0 ? lo.z : hi.z)));
        return result;
    }

#if UNITY_WEBGL && !UNITY_EDITOR
    // WebGL links this vertex program on its first draw. Submit one invisible
    // triangle during loading with the real vertex layout, before the first tear.
    void WarmShader()
    {
        var mesh=new Mesh { name="Yarn shader warmup" };
        mesh.vertices=new[]{Vector3.up,Vector3.up+Vector3.right*.001f,Vector3.up*1.001f};
        mesh.normals=new[]{Vector3.forward,Vector3.forward,Vector3.forward};
        mesh.tangents=new Vector4[3];
        mesh.colors=new Color[3];
        mesh.SetUVs(0,new Vector4[3]);
        mesh.SetUVs(1,new Vector2[3]);
        mesh.SetUVs(2,new Vector4[3]);
        mesh.SetUVs(3,new[]{Vector4.one*.25f,Vector4.one*.25f,Vector4.one*.25f});
        mesh.triangles=new[]{0,1,2};
        mesh.bounds = yarnBounds;
        for (int i=0;i<palette.Length;i++) palette[i]=Matrix4x4.identity;
        material.SetMatrixArray("_YarnBones",palette);
        material.SetTexture("_YarnOffset",Texture2D.blackTexture);
        Graphics.DrawMesh(mesh,surface.Space.localToWorldMatrix,material,owner.layer,null,0,null,
            ShadowCastingMode.Off,false);
        UnityEngine.Object.Destroy(mesh,1);
    }
#endif

    internal void SetVisible(bool visible) => owner.SetActive(visible);

    Piece CreatePiece()
    {
        var child = new GameObject("Opening") { layer = owner.layer };
        child.transform.SetParent(owner.transform, false);
        var renderer = child.AddComponent<MeshRenderer>();
        var piece = new Piece { renderer = renderer };
        child.AddComponent<MeshFilter>().sharedMesh = piece.mesh;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.sharedMaterial = material;
        return piece;
    }

    void SetAge(Piece piece, float value)
    {
        if (!piece.renderer.enabled) return;
        timing.SetTexture("_YarnOffset",piece.offsets.Texture);
        timing.SetFloat("_TearAge", value);
        piece.renderer.SetPropertyBlock(timing);
    }

    public void Update(float dt, StockingPatch patch)
    {
        // The mask and pressure are committed by Pull. Build the new strips
        // on the next update, while the moving patch still covers the split.
        // Keep following old fibres and use the solver clock for the new snap.
        bool breaking = damage.Count == previousCount+1 && patch.RuptureAge < .68f;
        if (revision != damage.Revision && breaking && pendingRevision != damage.Revision)
            pendingRevision = damage.Revision;
        else if (revision != damage.Revision)
        {
            surface.body.UpdateRelief(surface.bind, damage);
            material.SetVector("_YarnDye", damage.Style.dye.linear);
            material.SetFloat("_YarnDensity", damage.Style.density);
            if (pieces.Count > 0) SetAge(pieces[pieces.Count - 1], .68f);
            Rebuild();
            age = breaking ? Mathf.Max(0,patch.RuptureAge-dt) : .68f;
            if (pieces.Count > 0) SetAge(pieces[pieces.Count - 1], age);
            revision = damage.Revision;
            previousCount = damage.Count;
        }

        if (pieces.Count == 0)
            return;
        // A first grab can precede the idle warmup. Finish once before a moved
        // opening needs the lookup, never for the other stocking styles.
        if (!legChart && damage.Style.HasHem && (hemTops.x != damage.Style.Top || hemTops.y != damage.Style.Top || hemGrip.z != 0))
        {
            while (nextTile < indexed.Length)
            {
                if (!indexed[nextTile]) IndexTriangle(nextTile);
                nextTile++;
            }
            while (!legChart) BuildChartRow();
        }
        UpdatePalette();
        if (age < .68f)
        {
            age = Mathf.Min(.68f, age + dt);
            SetAge(pieces[pieces.Count - 1], age);
        }

        if (!moving && !patch.Active)
            return;
        moving = patch.Active;
        for (int i = 0; i < pieces.Count; i++)
        {
            Piece piece = pieces[i];
            bool affected = false;
            if (moving && profiles[i].point.w * patch.Side > 0)
                foreach (int triangle in piece.triangles)
                    if (patch.ContainsTriangle(triangle) || surface.body.Recovering(triangle))
                    {
                        affected = true;
                        break;
                    }
            if (affected || piece.displaced)
                Move(piece, patch, i == pieces.Count - 1 ? age : .68f, affected);
            piece.displaced = affected;
        }
    }

    void Move(Piece piece, StockingPatch patch, float age, bool affected)
    {
        int vertex = 0;
        foreach (var ring in piece.rings)
        {
            Vector3 offset = affected ? patch.OffsetAt(ring.triangle, ring.bary) : Vector3.zero;
            if (affected && age < .39f && ring.joinWeight > 0)
            {
                float release = age - (.025f + .28f * ring.delay);
                float connected = 1 - Mathf.SmoothStep(0, 1, Mathf.Clamp01(release / .075f));
                if (connected > 0)
                    offset = Vector3.Lerp(offset, patch.OffsetAt(ring.joinTriangle, ring.joinBary), connected * ring.joinWeight);
            }

            if (affected) offset += surface.body.RecoveryOffset(ring.triangle, ring.bary);
            piece.offsets.Set(vertex++,offset);
        }

        piece.offsets.Upload();
    }

    readonly int[] touched = new int[12];
    int touchedCount;
    void AddInfluence(int bone,float weight)
    {
        if (weight <= 0) return;
        if (influences[bone] == 0) touched[touchedCount++]=bone;
        influences[bone]+=weight;
    }

    void AddWeights(int vertex, float amount)
    {
        var w = surface.weights[vertex];
        AddInfluence(w.boneIndex0,w.weight0 * amount);
        AddInfluence(w.boneIndex1,w.weight1 * amount);
        AddInfluence(w.boneIndex2,w.weight2 * amount);
        AddInfluence(w.boneIndex3,w.weight3 * amount);
    }

    BoneWeight Skin(int a, int b, int c, Vector3 bary)
    {
        for (int k=0;k<touchedCount;k++) influences[touched[k]]=0;
        touchedCount=0;
        AddWeights(a, bary.x);
        AddWeights(b, bary.y);
        AddWeights(c, bary.z);
        int i0 = -1, i1 = -1, i2 = -1, i3 = -1;
        // Preserve the original lower-index tie break.
        Array.Sort(touched,0,touchedCount);
        for (int k=0;k<touchedCount;k++)
        {
            int i=touched[k];
            if (i0 < 0 || influences[i] > influences[i0])
            {
                i3 = i2;
                i2 = i1;
                i1 = i0;
                i0 = i;
            }
            else if (i1 < 0 || influences[i] > influences[i1])
            {
                i3 = i2;
                i2 = i1;
                i1 = i;
            }
            else if (i2 < 0 || influences[i] > influences[i2])
            {
                i3 = i2;
                i2 = i;
            }
            else if (i3 < 0 || influences[i] > influences[i3])
                i3 = i;
        }

        float a0 = influences[i0], a1 = i1 < 0 ? 0 : influences[i1], a2 = i2 < 0 ? 0 : influences[i2], a3 = i3 < 0 ? 0 : influences[i3];
        float sum = a0 + a1 + a2 + a3;
        return new BoneWeight
        {
            boneIndex0 = i0,
            boneIndex1 = Math.Max(0, i1),
            boneIndex2 = Math.Max(0, i2),
            boneIndex3 = Math.Max(0, i3),
            weight0 = a0 / sum,
            weight1 = a1 / sum,
            weight2 = a2 / sum,
            weight3 = a3 / sum
        };
    }

    // Intersect a radial ray with the bind mesh. This keeps the rim continuous
    // through the back seam and follows the non-circular cross-section of the knee.
    Sample Project(float x, float y)
    {
        float h = tear.point.y + y;
        // Movable cuffs clip complete strands in the shader. Keep their paths
        // so raising the cuff reveals the same yarn without a topology rebuild.
        if (h > damage.Style.Top && damage.Style.pattern != KnitPattern.ThighHigh)
            return default;
        return ProjectChart(originU + x / tear.circumference, h, tear.point.w, true);
    }

    // Reuse the radial bind-mesh index for the cuff grip. Reskin the actual
    // surface on every query so a grip follows both leg taper and animation.
    internal bool TryHemContact(float side, float u, float height, out Vector3 world)
    {
        world = default;
        if (height < ChartBottom || height > .82f) return false;
        int band = Band(height), key = Sector(band, 0, side);
        if (nextTile < indexed.Length && contactBands.Add(key))
        {
            float low = band / 250f - .0001f, high = (band + 1) / 250f + .0001f;
            foreach (int tileId in surface.grid.Nearby(height))
            {
                if (indexed[tileId]) continue;
                var tile = surface.grid.GetTile(tileId);
                int vertex = surface.body.triangles[tile.triangle];
                if (surface.bind[vertex].w * side <= 0 || tile.bounds.min.y > high || tile.bounds.max.y < low)
                    continue;
                IndexTriangle(tileId);
            }
        }
        var sample = ProjectChart(Mathf.Repeat(u, 1), height, side, false, false);
        if (!sample.valid) return false;
        world = surface.body.Contact(sample.triangle, sample.bary);
        return true;
    }

    Sample ProjectChart(float u, float h, float side, bool requireFabric, bool withWeights = true)
    {
        if (!bands.TryGetValue(Sector(Band(h), Mathf.FloorToInt(u * Sectors), side), out var candidates))
            return default;
        float angle = (u - .5f) * Tau;
        Vector3 radial = new Vector3(Mathf.Sin(angle), 0, Mathf.Cos(angle));
        Vector3 origin = new Vector3(Mathf.Sign(side) * (.031f + .047f * h), h, .05f * h - .013f);
        var tri = surface.body.triangles;
        foreach (int i in candidates)
        {
            int a = tri[i], b = tri[i + 1], c = tri[i + 2];
            Vector3 p = surface.bind[a], e = (Vector3)surface.bind[b] - p, f = (Vector3)surface.bind[c] - p;
            Vector3 cross = Vector3.Cross(radial, f);
            float det = Vector3.Dot(e, cross);
            if (Mathf.Abs(det) < 1e-10f)
                continue;
            Vector3 delta = origin - p;
            float s = Vector3.Dot(delta, cross) / det;
            if (s < -.0001f || s > 1.0001f)
                continue;
            Vector3 q = Vector3.Cross(delta, e);
            float t = Vector3.Dot(radial, q) / det;
            if (t < -.0001f || s + t > 1.0001f)
                continue;
            float distance = Vector3.Dot(f, q) / det;
            if (distance <= 0)
                continue;
            var w = new Vector3(1 - s - t, s, t);
            if (requireFabric && !surface.IsCloth(surface.uv[a] * w.x + surface.uv[b] * w.y + surface.uv[c] * w.z))
                return default;
            var point = origin + radial * distance;
            return new Sample
            {
                valid = true,
                point = point,
                normal = radial,
                weight = withWeights ? Skin(a, b, c, w) : default,
                triangle = i,
                bary = w,
                anchor = new Vector4(point.x, point.y, point.z, side)
            };
        }

        return default;
    }

    void BuildChartRow()
    {
        if (chartData == null) chartData = new Color32[chartStride * ChartPlanes];
        float side = chartRow < ChartRows ? -1f : 1f;
        float h = ChartBottom + (chartRow % ChartRows) / ChartStepsPerMetre;
        for (int column = 0; column < ChartColumns; column++)
        {
            Sample s = ProjectChart((column + .5f) / ChartColumns, h, side, false);
            if (!s.valid) continue;
            int pixel = chartRow * ChartColumns + column;
            int radius = Mathf.RoundToInt(StockingDamage.Radial(s.anchor).magnitude * 100000f);
            chartData[pixel] = new Color32((byte)(radius >> 8), (byte)radius, 0, 255);
            SaveWeight(pixel, s.weight.boneIndex0, s.weight.weight0);
            SaveWeight(pixel, s.weight.boneIndex1, s.weight.weight1);
            SaveWeight(pixel, s.weight.boneIndex2, s.weight.weight2);
            SaveWeight(pixel, s.weight.boneIndex3, s.weight.weight3);
        }
        if (++chartRow < ChartRows * 2) return;
        legChart = new Texture2D(ChartColumns, ChartRows * 2 * ChartPlanes, TextureFormat.RGBA32, false, true)
        {
            name = "Stocking leg cross sections", filterMode = FilterMode.Bilinear,
            wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp
        };
        legChart.SetPixelData(chartData, 0);
        legChart.Apply(false, true);
        chartData = null;
        material.SetTexture("_YarnLegChart", legChart);
        material.SetVector("_YarnChartDimensions", new Vector4(ChartBottom, ChartStepsPerMetre, ChartRows, 1f / legChart.height));
    }

    void SaveWeight(int pixel, int bone, float weight)
    {
        if (weight <= 0) return;
        int id = Register(bone, weight);
        ref Color32 packed = ref chartData[pixel + (1 + id / 4) * chartStride];
        byte value = (byte)Mathf.RoundToInt(255 * weight);
        switch (id % 4)
        {
            case 0: packed.r = value; break;
            case 1: packed.g = value; break;
            case 2: packed.b = value; break;
            default: packed.a = value; break;
        }
    }

    void StorePath()
    {
        building.Add(path.ToArray());
        path.Clear();
    }

    void Strand(Sample[] path)
    {
        // A severed filament disappears when its root is consumed by another tear.
        // The two long perimeter paths can instead be split into surviving sections.
        if (path[0].filament && path[0].hidden)
            return;
        int last = -1;
        int lastShadow = -1;
        for (int j = 0; j < path.Length; j++)
        {
            Sample p = path[j];
            if (!p.valid || p.hidden)
            {
                last = lastShadow = -1;
                continue;
            }

            Vector3 before = j > 0 && path[j - 1].valid ? path[j - 1].point : p.point;
            Vector3 after = j + 1 < path.Length && path[j + 1].valid ? path[j + 1].point : p.point;
            Vector3 tangent = (after - before).normalized;
            if (tangent.sqrMagnitude < .1f)
            {
                last = lastShadow = -1;
                continue;
            }

            Vector3 side = Vector3.Cross(tangent, p.normal).normalized;
            var direction = new Vector4(tangent.x, tangent.y, tangent.z, p.anchor.w);
            // A soft contact strip follows the leg under the raised thread.
            // Its offset depends on the fibre height and the current main light.
            Vector3 relief = p.relief;
            float clearance = Vector3.Distance(p.point, (Vector3)p.anchor);
            float spread = p.thickness + .00048f + clearance * .43f;
            current.rings.Add(p);
            current.triangles.Add(p.triangle);
            if (p.joinWeight > 0) current.triangles.Add(p.joinTriangle);
            int shadow = vertexCount;
            float strength = Mathf.Min(.42f, .82f * p.thickness / spread);
            for (int k = -1; k <= 1; k++)
            {
                ref var v = ref vertices[vertexCount++];
                v.position = (Vector3)p.anchor + relief + p.normal * .00018f + side * (spread * k);
                v.normal = p.normal;
                v.tangent = direction;
                v.recoil = new Vector4(0, 0, 0, -clearance);
                v.color = new Color(0, p.delay, fresh ? 1 : 0, k == 0 ? strength : 0);
            }

            JoinStrip(lastShadow, shadow);
            lastShadow = shadow;

            // Expand perpendicular to the skinned strand in the vertex shader.
            // A shared middle row keeps subpixel yarn continuous at oblique angles.
            int first = vertexCount;
            Vector3 kick = fresh ? p.kick : Vector3.zero;
            for (int k = 0; k < StripWidth; k++)
            {
                ref var v = ref vertices[vertexCount++];
                v.position = p.point + relief;
                v.normal = p.normal;
                v.tangent = direction;
                v.recoil = new Vector4(kick.x, kick.y, kick.z, p.thickness);
                v.color = new Color(p.light, p.delay, fresh ? 1 : 0, k * .5f);
            }
            JoinStrip(last, first);
            last = first;
        }
    }

    bool Covered(Vector4 anchor,int first)
    {
        for (int i = first; i < damage.Count; i++)
        {
            var other = damage.Tears[i];
            if (other.seed == tear.seed || other.point.w * tear.point.w < 0)
                continue;
            float dy = anchor.y - other.point.y;
            if (Mathf.Abs(dy) >= other.height)
                continue;
            float dx = (Mathf.Repeat(StockingDamage.U(anchor) - StockingDamage.U(other.point) + .5f, 1) - .5f) * other.circumference;
            if (dx > other.Border(dy, -1) && dx < other.Border(dy, 1))
                return true;
        }

        return false;
    }

    void JoinStrip(int previous, int current)
    {
        if (previous < 0)
            return;
        for (int k = 0; k < StripWidth - 1; k++)
        {
            indices.Add(previous + k);
            indices.Add(current + k);
            indices.Add(previous + k + 1);
            indices.Add(previous + k + 1);
            indices.Add(current + k);
            indices.Add(current + k + 1);
        }
    }

    void Rim(int side)
    {
        for (int j = 0; j <= 152; j++)
        {
            float level = Mathf.Sin(Mathf.PI * (j / 152f - .5f));
            float y = tear.TipHeight(level < 0 ? -1 : 1) * level;
            float x = tear.Border(y, side);
            var p = Project(x, y);
            if (p.valid)
            {
                float bunch = .36f + .32f * Mathf.Sin(221 * y + tear.phase * side) + .32f * TearProfile.Random01(j / 3, side + tear.noiseSeed);
                float endFade = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.58f, .96f, Mathf.Abs(level)));
                p.thickness = (.00008f + .00070f * bunch * bunch) * (.18f + .82f * endFade);
                p.point += p.normal * (.00048f + .00085f * bunch);
                p.kick = (p.normal * .004f - Vector3.Cross(Vector3.up, p.normal) * side * .005f) * bunch;
                p.delay = .17f + .63f * Mathf.Abs(level) + .13f * bunch;
                p.light = .72f + .27f * bunch;
            }

            path.Add(p);
        }

        StorePath();
    }

    // Follow both diagonals of the actual net. Find entry and exit along each
    // strand so the loose ends remain attached to the diamonds after recoil.
    void NetCourses()
    {
        float u = StockingDamage.U(tear.point) * 24;
        float v = tear.point.y * 64;
        float metres = tear.circumference / 24f;
        int id = 0;
        for (int direction = -1; direction <= 1; direction += 2)
        {
            float origin = u + direction * v;
            int reach = Mathf.CeilToInt(tear.height * 64 + 1.6f * tear.width / metres) + 1;
            for (int lane = Mathf.FloorToInt(origin) - reach; lane <= Mathf.CeilToInt(origin) + reach; lane++)
            {
                bool inside = false;
                float startX = 0, startY = 0;
                for (int j = 0; j <= 96; j++)
                {
                    float level = j / 48f - 1;
                    float y = tear.TipHeight(level < 0 ? -1 : 1) * level;
                    float x = (lane - origin - direction * y * 64) * metres;
                    bool open = j < 96 && x > tear.Border(y,-1) && x < tear.Border(y,1);
                    if (open && !inside)
                    {
                        startX = x;
                        startY = y;
                    }
                    if (!open && inside && y - startY > .003f)
                    {
                        float bias = TearProfile.Random01(id, tear.noiseSeed);
                        Sample join = Project(Mathf.Lerp(startX,x,bias),Mathf.Lerp(startY,y,bias));
                        if (join.valid)
                        {
                            float delay = .18f + .55f * bias;
                            Filament(id++,startX,startY,x,y,join,delay,false);
                            Filament(id++,x,y,startX,startY,join,delay,false);
                        }
                    }
                    inside = open;
                }
            }
        }
    }

    // Broken courses are built as two matching halves. Their tips share a
    // position under tension, then retract to different curled resting lengths.
    void Course(int index, bool survives)
    {
        float r = TearProfile.Random01(index, tear.noiseSeed + 73);
        float bias = TearProfile.Random01(index, tear.noiseSeed + 4);
        // Neighbouring courses fail in small bundles, leaving uneven gaps.
        float group = TearProfile.Random01(index / 4, tear.noiseSeed + 12);
        float row = (index / 4 + .16f + .62f * group + .052f * (index % 4) + .038f * r) / 12f;
        float level = survives ? (index % 2 == 0 ? 1 : -1) * (.62f + .34f * r) : Mathf.Lerp(-.96f, .96f, row);
        if (survives && index % 5 == 0)
            level = .98f * (r - .5f);
        float y = tear.TipHeight(level < 0 ? -1 : 1) * level;

        float y2 = Mathf.Clamp(y + (bias - .5f) * .011f + tear.lean * .025f, -.98f * tear.TipHeight(-1), .98f * tear.TipHeight(1));
        float x = tear.Border(y, -1), x2 = tear.Border(y2, 1);
        Sample left = Project(x, y), right = Project(x2, y2);
        if (!left.valid || !right.valid)
            return;
        float split = .31f + .38f * r;
        Sample join = Project(Mathf.Lerp(x, x2, split), Mathf.Lerp(y, y2, split));
        if (!join.valid)
            return;
        join.point += join.normal * (.003f + .004f * bias);
        float delay = .10f + .56f * Mathf.Abs(level) + .30f * bias;
        Filament(index, x, y, x2, y2, join, delay, survives);
        if (!survives)
            Filament(index + 127, x2, y2, x, y, join, delay, false);
    }

    void Filament(int id, float x, float y, float far, float endY, Sample join, float delay, bool bridge)
    {
        float r = TearProfile.Random01(id, tear.noiseSeed + 21);
        float bend = TearProfile.Random01(id, tear.noiseSeed + 43);
        float length = bridge ? 1 : Mathf.Min(.49f, (.002f + .022f * r * r) / Mathf.Max(.004f, Mathf.Abs(far - x)));
        int steps = bridge ? 18 : 9;
        Vector3 root = default;
        for (int j = 0; j <= steps; j++)
        {
            float t = j / (float)steps;
            float bow = bridge ? 4 * t * (1 - t) : t * t;
            float curl = Mathf.Sin(t * (5 + 7 * bend) + id) * bow;
            float slack = bridge ? .25f + .65f * r : 1;
            float px = Mathf.Lerp(x, far, length * t);
            float py = Mathf.Lerp(y, endY, length * t) - bow * (.0006f + .005f * bend) * slack + .0013f * curl * slack;
            if (!bridge)
            {
                px -= Mathf.Sign(far - x) * t * t * t * (.001f + .004f * bend + .0012f * curl);
                py += bow * (bend - .38f) * .016f;
                // Loose cut ends occasionally hook back toward the rolled edge.
                float hook = Mathf.Max(0, (t - .54f) / .46f);
                float loop = hook * (2.4f + 2.7f * r);
                px += Mathf.Sign(far-x) * .0024f * hook * Mathf.Sin(loop);
                py += (bend > .5f ? 1 : -1) * .0016f * hook * (1-Mathf.Cos(loop));
            }

            Sample p = Project(px, py);
            if (!p.valid)
            {
                path.Clear();
                return;
            }

            p.thickness = (.00011f + .00016f * bend) * (bridge ? 1 : 1 - .81f * t);
            p.point += p.normal * (.00045f + bow * (.00055f + .0019f * r));
            if (j == 0)
                root = p.point;
            p.kick = bridge ? p.normal * (bow * .007f) : Vector3.Lerp(root, join.point, t) - p.point;
            p.joinTriangle = join.triangle;
            p.joinBary = join.bary;
            p.joinWeight = bridge ? 0 : t;
            if ((tear.pattern == KnitPattern.Lace || tear.pattern == KnitPattern.ThighHigh) && damage.Style.weave)
                p.thickness *= 1 + 1.4f * damage.Style.weave.GetPixelBilinear(StockingDamage.U(p.anchor) * 6, p.anchor.y * 14).r;
            if (tear.pattern == KnitPattern.Net)
                p.thickness *= 2.25f;
            p.filament = true;
            p.delay = delay;
            p.light = .56f + .36f * bend;
            path.Add(p);
        }

        StorePath();
    }

    void Rebuild()
    {
        int shared = 0;
        while (shared < cached.Count && shared < damage.Count && profiles[shared].Equals(damage.Tears[shared]))
            shared++;
        while (pieces.Count > shared)
        {
            pieces[pieces.Count - 1].Dispose();
            pieces.RemoveAt(pieces.Count - 1);
        }
        cached.RemoveRange(shared, cached.Count - shared);
        profiles.RemoveRange(shared, profiles.Count - shared);
        foreach (var profile in damage.Tears)
        {
            tear = profile;
            fresh = damage.Count > previousCount && tear.seed == damage.Count;
            int index = tear.seed - 1;
            if (index == cached.Count)
            {
                building = new List<Sample[]>();
                originU = StockingDamage.U(tear.point);
                if (nextTile < indexed.Length)
                {
                    foreach (int tileId in surface.grid.Nearby(tear.point.y))
                    {
                        if (indexed[tileId]) continue;
                        var tile = surface.grid.GetTile(tileId);
                        int a = surface.body.triangles[tile.triangle];
                        if (surface.bind[a].w * tear.point.w <= 0 || tile.bounds.min.y > tear.point.y + tear.height + .006f || tile.bounds.max.y < tear.point.y - tear.height - .006f)
                            continue;
                        IndexTriangle(tileId);
                    }
                }

                if (tear.pattern == KnitPattern.Net)
                    NetCourses();
                else
                {
                    Rim(-1);
                    Rim(1);
                    float brokenShare = Mathf.Lerp(.46f, .96f, tear.strength);
                    float bridgeShare = Mathf.Lerp(.86f, .22f, tear.strength);
                    // Fail neighbouring courses in uneven bundles. Hard tugs
                    // sever more bridges, instead of every hole retaining the
                    // same evenly spaced cross threads.
                    for (int i = 0; i < 48; i++)
                        if (TearProfile.Random01(i / 2, tear.noiseSeed + 211) < brokenShare)
                            Course(i, false);
                    for (int i = 48; i < 59; i++)
                        if (TearProfile.Random01(i, tear.noiseSeed + 307) < bridgeShare)
                            Course(i, true);
                }
                profiles.Add(tear);
                cached.Add(building);
                building = null;
            }

            // Appending on the other leg cannot hide these strands or change
            // their pressure. Undo and style switches still check the full union.
            bool append = index < shared && shared == previousCount && damage.Count == shared + 1;
            if (append && tear.point.w * damage.Tears[shared].point.w < 0) continue;

            // Undo and merged holes can change both visibility and support.
            // Compare the actual samples, including those across the UV seam.
            bool dirty = index == pieces.Count;
            if (dirty) pieces.Add(CreatePiece());
            foreach (var curve in cached[index])
                for (int j = 0; j < curve.Length; j++)
                {
                    ref Sample p = ref curve[j];
                    if (!p.valid) continue;
                    // Appending a tear cannot uncover old yarn. Undo and style
                    // changes still evaluate the complete union.
                    bool hidden=append ? p.hidden || Covered(p.anchor,shared) : Covered(p.anchor,0);
                    var tri=surface.body.triangles;
                    var changed=surface.body.reliefChanged;
                    if (index<shared && hidden==p.hidden && !changed[tri[p.triangle]] &&
                        !changed[tri[p.triangle+1]] && !changed[tri[p.triangle+2]]) continue;
                    Vector3 relief = surface.body.ReliefAt(p.triangle, p.bary);
                    dirty |= hidden != p.hidden || !relief.Equals(p.relief);
                    p.hidden = hidden;
                    p.relief = relief;
                }
            if (!dirty) continue;
            current = pieces[index];
            current.rings.Clear();
            current.triangles.Clear();
            current.displaced = false;
            int maxRings = 0;
            foreach (var curve in cached[index]) maxRings += curve.Length;
            int required = maxRings * StripWidth * 2;
            if (vertices.Length < required) vertices = new YarnVertex[required];
            if (current.rings.Capacity < maxRings) current.rings.Capacity = maxRings;
            vertexCount = 0;
            indices.Clear();
            foreach (var curve in cached[index])
                Strand(curve);
            Upload(current);
            SetAge(current,.68f);
        }
        current = null;
    }

    void Upload(Piece piece)
    {
        var mesh = piece.mesh;
        var renderer = piece.renderer;
        mesh.Clear(false);
        renderer.enabled = indices.Count > 0;
        if (!renderer.enabled)
            return;
        piece.offsets.Resize(piece.rings.Count);
        for (int i=0;i<piece.rings.Count;i++)
        {
            var w=piece.rings[i].weight;
            var ids=new Vector4(Register(w.boneIndex0,w.weight0),Register(w.boneIndex1,w.weight1),
                Register(w.boneIndex2,w.weight2),Register(w.boneIndex3,w.weight3));
            var blend=new Vector4(w.weight0,w.weight1,w.weight2,w.weight3);
            var uv=piece.offsets.UV(i);
            for (int k=0;k<StripWidth*2;k++)
            {
                ref var v = ref vertices[i * StripWidth * 2 + k];
                v.jointIds = ids;
                v.jointWeights = blend;
                v.offsetUV = uv;
            }
        }
        piece.offsets.Upload();
        mesh.SetVertexBufferParams(vertexCount, Layout);
        mesh.SetVertexBufferData(vertices, 0, 0, vertexCount);
        mesh.SetTriangles(indices,0,false);
        // Shader skinning moves the mesh outside the bind-pose bounds.
        mesh.bounds = yarnBounds;
    }

    public void Dispose()
    {
        foreach (var piece in pieces) piece.Dispose();
        if (owner)
            UnityEngine.Object.Destroy(owner);
        if (legChart) UnityEngine.Object.Destroy(legChart);
        UnityEngine.Object.Destroy(material);
    }
}
