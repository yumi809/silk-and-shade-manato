using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public sealed class StockingSurface
{
    public const int Format = 0x33465253; // SRF3
    public static bool UsesMesh(string name) => name == "body" || name == "Lining";

    public sealed class Part
    {
        public readonly SkinnedMeshRenderer renderer;
        public readonly int[] triangles;
        public readonly GrabRegion[] regions;
        public readonly Vector3[] centers, positions, normals;
        public readonly Matrix4x4[] poses;
        public readonly BoneWeight[] weights;
        readonly Transform[] bones;
        readonly Matrix4x4[] matrices;
        readonly Vector3[] rest, restNormals, blink;
        internal Vector3 BindPosition(int index) => rest[index];
        internal BodiceMotion bodice;
        internal Vector2[] bodiceWeights;
        readonly int[] sampled;
        int generation;
        float blinkWeight;
        // Spatially adjacent triangles share a leaf. Each node records the bones
        // that can move it; skinning only happens after a ray reaches a leaf.
        const int LeafSize = 16;
        struct PickNode
        {
            public Bounds bounds;
            public int boneStart, boneCount;
        }
        readonly int[] pickOrder, pickBones, pickStack, pickLeaves;
        readonly PickNode[] pickNodes;
        readonly int leafBase;
        readonly int[] matrixSample;
        readonly Matrix4x4[] absoluteMatrices;
        Matrix4x4 worldToLocal;
        bool sampleNormals;
        static Vector3 ReadPoint(BinaryReader reader) => new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        public Part(BinaryReader reader, Transform root, string name, SkinnedMeshRenderer source = null)
        {
            renderer = source ? source : root.Find(name).GetComponent<SkinnedMeshRenderer>();
            bones = renderer.bones;
            // An additional face mesh needs depth testing, but no baked cloth data.
            bool occluder = reader == null;
            int count = occluder ? renderer.sharedMesh.vertexCount : reader.ReadInt32();
            if (renderer.sharedMesh.vertexCount != count)
                throw new InvalidDataException("Rebake interaction data for " + name);
            positions = new Vector3[count];
            normals = new Vector3[count];
            sampled = new int[count];
            var mesh = renderer.sharedMesh;
            bool shared = occluder || UsesMesh(name);
            int indexCount = occluder ? 0 : reader.ReadInt32();
            triangles = shared ? mesh.triangles : new int[indexCount];
            if (occluder) indexCount = triangles.Length;
            if (triangles.Length != indexCount)
                throw new InvalidDataException("Interaction topology changed for " + name);
            if (!shared)
                for (int i = 0; i < triangles.Length; i++)
                    triangles[i] = reader.ReadInt32();
            regions = new GrabRegion[triangles.Length / 3];
            var positiveSide = new bool[regions.Length];
            for (int i = 0; !occluder && i < regions.Length; i++)
            {
                regions[i] = (GrabRegion)reader.ReadByte();
                positiveSide[i] = reader.ReadBoolean();
            }

            // These meshes already retain CPU data for clothing deformation.
            if (shared)
            {
                poses = mesh.bindposes;
                rest = mesh.vertices;
                restNormals = name == "body" ? mesh.normals : new Vector3[count];
                weights = mesh.boneWeights;
            }
            else
            {
                poses = new Matrix4x4[reader.ReadInt32()];
                for (int i = 0; i < poses.Length; i++)
                    for (int j = 0; j < 16; j++)
                        poses[i][j] = reader.ReadSingle();
                rest = new Vector3[count];
                restNormals = new Vector3[count];
                weights = new BoneWeight[count];
                if (reader.ReadBoolean())
                    blink = new Vector3[count];
                for (int i = 0; i < count; i++)
                {
                    rest[i] = ReadPoint(reader);
                    if (name == "body")
                        restNormals[i] = ReadPoint(reader);
                    if (blink != null)
                        blink[i] = ReadPoint(reader);
                    weights[i] = new BoneWeight
                    {
                        boneIndex0 = reader.ReadInt32(),
                        weight0 = reader.ReadSingle(),
                        boneIndex1 = reader.ReadInt32(),
                        weight1 = reader.ReadSingle(),
                        boneIndex2 = reader.ReadInt32(),
                        weight2 = reader.ReadSingle(),
                        boneIndex3 = reader.ReadInt32(),
                        weight3 = reader.ReadSingle()
                    };
                }
            }
            matrices = new Matrix4x4[poses.Length];

            // Reconstruct exact bind-space centres once. Hair and sleeve bones
            // can override the geometric side, so retain that bit from the bake.
            centers = new Vector3[regions.Length];
            for (int i = 0; i < regions.Length; i++)
            {
                int t = i * 3;
                Vector3 center = (rest[triangles[t]] + rest[triangles[t+1]] + rest[triangles[t+2]]) / 3;
                var region = regions[i];
                if (region == GrabRegion.Ribbon || region == GrabRegion.Tail ||
                    region == GrabRegion.Fringe || region == GrabRegion.Sleeve)
                    center.x = (positiveSide[i] ? 1 : -1) * Mathf.Max(.001f, Mathf.Abs(center.x));
                centers[i] = center;
            }

            // Sort in undeformed bind space; the exact test still uses the
            // original triangle index and the current skinned vertex positions.
            int triCount = regions.Length;
            var keys = new int[triCount];
            pickOrder = new int[triCount];
            var extent = new Bounds(rest[0], Vector3.zero);
            foreach (var point in rest) extent.Encapsulate(point);
            Vector3 lower = extent.min, size = extent.size;
            Vector3 scale = new Vector3(1023f / Mathf.Max(size.x, .0001f),
                1023f / Mathf.Max(size.y, .0001f), 1023f / Mathf.Max(size.z, .0001f));
            for (int tri = 0; tri < triCount; tri++)
            {
                int t = tri * 3;
                Vector3 c = (rest[triangles[t]] + rest[triangles[t+1]] + rest[triangles[t+2]]) / 3;
                Vector3 cell = Vector3.Scale(c - lower, scale);
                keys[tri] = Spread((int)cell.x) | (Spread((int)cell.y) << 1) | (Spread((int)cell.z) << 2);
                pickOrder[tri] = t;
            }
            Array.Sort(keys, pickOrder);
            int leaves = (triCount + LeafSize - 1) / LeafSize;
            leafBase = Mathf.NextPowerOfTwo(Mathf.Max(1, leaves));
            pickNodes = new PickNode[leafBase * 2];
            pickStack = new int[32]; // at most 31 levels for a CLR array
            pickLeaves = new int[leaves];
            matrixSample = new int[bones.Length];
            absoluteMatrices = new Matrix4x4[bones.Length];
            var nodeBones = new List<int>();
            var seen = new int[bones.Length];
            void IncludeBone(int id, int leaf)
            {
                if (seen[id] == leaf) return;
                seen[id] = leaf;
                nodeBones.Add(id);
            }

            for (int leaf = 0; leaf < leaves; leaf++)
            {
                int first = leaf * LeafSize;
                int end = Mathf.Min(triCount, first + LeafSize);
                ref var node = ref pickNodes[leafBase + leaf];
                node.boneStart = nodeBones.Count;
                node.bounds = new Bounds(rest[triangles[pickOrder[first]]], Vector3.zero);
                for (int j = first; j < end; j++)
                    for (int corner = 0; corner < 3; corner++)
                    {
                        int v = triangles[pickOrder[j] + corner];
                        node.bounds.Encapsulate(rest[v]);
                        if (blink != null) node.bounds.Encapsulate(rest[v] + blink[v]);
                        var w = weights[v];
                        IncludeBone(w.boneIndex0, leaf + 1);
                        if (w.weight1 > 0) IncludeBone(w.boneIndex1, leaf + 1);
                        if (w.weight2 > 0) IncludeBone(w.boneIndex2, leaf + 1);
                        if (w.weight3 > 0) IncludeBone(w.boneIndex3, leaf + 1);
                    }
                // Bounds.Expand grows the full diameter. Include all possible
                // local displacements before transforming the node by its bones.
                bool upper = (name == "body" || name == "hair" || name == "Body" || name == "Body2")
                    && node.bounds.max.y >= 1.03f && node.bounds.min.y <= 1.36f;
                node.bounds.Expand(upper ? 2 * BodiceMotion.Limit + .002f : name == "body" ? .056f : .002f);
                node.boneCount = nodeBones.Count - node.boneStart;
                nodeBones.Sort(node.boneStart, node.boneCount, Comparer<int>.Default);
            }
            // Merge sorted palettes rather than re-scanning vertices at every level.
            for (int i = leafBase - 1; i > 0; i--)
            {
                var left = pickNodes[i * 2];
                var right = pickNodes[i * 2 + 1];
                if (right.boneCount == 0) { pickNodes[i] = left; continue; }
                ref var node = ref pickNodes[i];
                node.bounds = left.bounds;
                node.bounds.Encapsulate(right.bounds);
                node.boneStart = nodeBones.Count;
                int l = left.boneStart, r = right.boneStart;
                int le = l + left.boneCount, re = r + right.boneCount;
                while (l < le || r < re)
                {
                    int a = l < le ? nodeBones[l] : int.MaxValue;
                    int b = r < re ? nodeBones[r] : int.MaxValue;
                    nodeBones.Add(Math.Min(a, b));
                    if (a <= b) l++;
                    if (b <= a) r++;
                }
                node.boneCount = nodeBones.Count - node.boneStart;
            }
            pickBones = nodeBones.ToArray();
        }

        // Interleave ten bits from each axis into a 30-bit Morton key.
        static int Spread(int value)
        {
            value &= 1023;
            value = (value | value << 16) & 0x030000ff;
            value = (value | value << 8) & 0x0300f00f;
            value = (value | value << 4) & 0x030c30c3;
            return (value | value << 2) & 0x09249249;
        }
        // Relief is the permanent shape for this damage revision. Only vertices
        // with pressure need updating while the cloth lifts or settles.
        Mesh originalMesh, reliefMesh;
        Vector3[] relief, remaining;
        const int PaletteSize = 16;
        int[] slots;
        int[] legBones;
        readonly Matrix4x4[] legMatrices = new Matrix4x4[PaletteSize];
        readonly ClothOffsets recovery = new ClothOffsets();
        bool hadRecovery;
        internal bool HasPressure => pressureVertices.Count != 0;
        public Texture RecoveryTexture => recovery.Texture ? (Texture)recovery.Texture : Texture2D.blackTexture;
        internal bool[] reliefChanged { get; private set; }
        int reliefRevision = -1;
        struct PressureVertex
        {
            public int index;
            public Vector3 previous;
            public float delay;
        }

        readonly List<PressureVertex> pressureVertices = new List<PressureVertex>();
        bool rising;
        float lastRelease;
        float hemTop;
        Vector2 hemOffsets;
        Vector4 hemGrip;
        Vector4[] hemBind;
        StockingDamage hemDamage;
        Vector4 reliefAnchor;
        float reliefRadius, reliefAge;
        bool hemDirty, hasHem;

        internal void SetHemCoverage(float top, Vector2 offsets, Vector4 grip, bool visibleHem)
        {
            if (hasHem == visibleHem && hemTop == top && hemOffsets.Equals(offsets) && hemGrip.Equals(grip)) return;
            hasHem = visibleHem;
            hemTop = top;
            hemOffsets = offsets;
            hemGrip = grip;
            hemDirty = true;
        }

        // Install stable lookup coordinates once. Tears never replace the
        // skinned mesh or invalidate its position, normal and tangent streams.
        internal void PrepareRelief(Vector4[] bind)
        {
            hemBind = bind;
            originalMesh=renderer.sharedMesh;
            reliefMesh=UnityEngine.Object.Instantiate(originalMesh);
            reliefMesh.name="Stocking skin";
            relief=new Vector3[rest.Length];
            remaining=new Vector3[rest.Length];
            reliefChanged=new bool[rest.Length];
            var used=new HashSet<int>();
            var indices=new List<int>();
            for (int i=0;i<bind.Length;i++)
            {
                if (Mathf.Abs(bind[i].w)!=1) continue;
                indices.Add(i);
                var w=weights[i];
                used.Add(w.boneIndex0);
                if (w.weight1>0) used.Add(w.boneIndex1);
                if (w.weight2>0) used.Add(w.boneIndex2);
                if (w.weight3>0) used.Add(w.boneIndex3);
            }
            legBones=new int[used.Count];
            used.CopyTo(legBones);
            if (legBones.Length > PaletteSize)
                throw new InvalidDataException("Leg rig exceeds the recovery shader palette");
            var remap = new int[poses.Length];
            for (int i = 0; i < legBones.Length; i++) remap[legBones[i]] = i;
            var jointIds = new Vector4[rest.Length];
            var jointWeights = new Vector4[rest.Length];
            legVertices=indices.ToArray();
            slots=new int[rest.Length];
            radialDirections = new Vector2[legVertices.Length];
            chartU = new float[legVertices.Length];
            recovery.Resize(legVertices.Length);
            var uv=new Vector2[rest.Length];
            for (int k=0;k<legVertices.Length;k++)
            {
                int vertex = legVertices[k];
                var w = weights[vertex];
                jointIds[vertex] = new Vector4(remap[w.boneIndex0], remap[w.boneIndex1], remap[w.boneIndex2], remap[w.boneIndex3]);
                jointWeights[vertex] = new Vector4(w.weight0, w.weight1, w.weight2, w.weight3);
                slots[vertex]=k;
                radialDirections[k] = StockingDamage.Radial(bind[legVertices[k]]).normalized;
                chartU[k] = StockingDamage.U(bind[legVertices[k]]);
                uv[legVertices[k]]=recovery.UV(k);
            }
            recovery.Upload();
            reliefMesh.SetUVs(3,uv);
            reliefMesh.SetUVs(4,jointIds);
            reliefMesh.SetUVs(5,jointWeights);
            renderer.sharedMesh=reliefMesh;
        }

        int[] legVertices;
        Vector2[] radialDirections;
        float[] chartU;

        internal void UpdateRelief(Vector4[] bind, StockingDamage damage, bool animate = false)
        {
            hemDamage = damage;
            if (reliefRevision == damage.Revision) return;
            recovery.Clear();
            pressureVertices.Clear();
            rising = animate && damage.Count > 0;
            var tear = rising ? damage.Tears[damage.Count - 1] : default;
            foreach (int i in legVertices)
            {
                Vector4 p = bind[i];
                Vector3 previous = relief[i];
                int slot = slots[i];
                Vector2 radial = radialDirections[slot];
                float height = damage.Relief(p, chartU[slot]);
                float loss = height != 0 ? damage.SupportLoss(p, chartU[slot]) : 0;
                relief[i] = new Vector3(radial.x, 0, radial.y) * (height * (1 - loss));
                reliefChanged[i] = !previous.Equals(relief[i]);
                remaining[i] = Vector3.zero;
                rest[i] = (Vector3)p + relief[i];
                if (relief[i].sqrMagnitude > 0 || (rising && previous.sqrMagnitude > 0))
                {
                    float along = rising ? Mathf.Clamp01(Mathf.Abs(p.y - tear.point.y) / tear.height) : 0;
                    float delay = .03f + .13f * along;
                    float target = height * (1 - loss);
                    float from = rising ? previous.x * radial.x + previous.z * radial.y : target;
                    recovery.Set(slot, new Vector3(from, target, delay), loss);
                    pressureVertices.Add(new PressureVertex
                    {
                        index = i,
                        previous = previous,
                        delay = delay
                    });
                }
            }
            if (HasPressure) recovery.Upload();
            lastRelease = 0;
            hadRecovery = false;
            hemDirty = hasHem;
            reliefRevision = damage.Revision;
        }

        // Match KnitContact in ToonBody. The facing term prevents a pinch on
        // the shin from releasing pressure on the opposite side of the calf.
        static float Contact(Vector4 point, Vector4 anchor, Vector2 radial, Vector2 outward, float radius, float release)
        {
            if (release <= 0 || point.w * anchor.w <= 0)
                return 1;
            float distance = Vector3.Distance(point, anchor) / radius;
            if (distance >= 1.06f)
                return 1;
            float facing = Vector2.Dot(radial, outward);
            float side = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-.12f, .55f, facing));
            float falloff = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.32f, 1.06f, distance));
            return 1 - release * side * falloff;
        }

        internal void AdvanceRelief(Vector4[] bind, Vector4 anchor, float radius, float release, float age)
        {
            reliefAnchor = anchor;
            reliefRadius = radius;
            reliefAge = age;
            if (pressureVertices.Count == 0 || (!hemDirty && !rising && !hadRecovery && release == lastRelease))
                return;

            hemDirty = false;
            Vector2 outward = StockingDamage.Radial(anchor).normalized;
            bool displaced=false;
            for (int k=0;k<pressureVertices.Count;k++)
            {
                var vertex=pressureVertices[k];
                int i=vertex.index;
                Vector3 shape=relief[i];
                if (rising)
                    shape=Vector3.Lerp(vertex.previous,shape,Mathf.SmoothStep(0,1,(age-vertex.delay)/.17f));
                shape*=Contact(bind[i],anchor,radialDirections[slots[i]],outward,radius,release);
                displaced |= (shape - relief[i]).sqrMagnitude > 0;
                if (hasHem)
                {
                    float offset = bind[i].w < 0 ? hemOffsets.x : hemOffsets.y;
                    offset += HosieryStyle.GripOffset(bind[i].w, chartU[slots[i]], hemGrip);
                    // Match KnitHemSupport for both picking and the moving surface.
                    float depth = hemTop + offset - bind[i].y;
                    shape *= Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-.001f, .001f, depth));
                }
                rest[i]=(Vector3)bind[i]+shape;
                remaining[i]=shape-relief[i];
            }
            hadRecovery=displaced;
            lastRelease = release;
            rising = rising && age < .34f;
        }

        // Only the bone palette changes every frame. The GPU reconstructs the
        // same signed displacement as AdvanceRelief without a texture round trip.
        internal void SetReliefPalette(MaterialPropertyBlock state)
        {
            if (!HasPressure) return;
            var local = renderer.transform.worldToLocalMatrix;
            for (int k = 0; k < legBones.Length; k++)
            {
                int id = legBones[k];
                legMatrices[k] = local * bones[id].localToWorldMatrix * poses[id];
            }
            state.SetMatrixArray("_KnitBones", legMatrices);
        }

        internal bool Recovering(int triangle)
        {
            return (rising || lastRelease != 0 || hasHem) &&
                (remaining[triangles[triangle]].sqrMagnitude > 0 ||
                 remaining[triangles[triangle + 1]].sqrMagnitude > 0 ||
                 remaining[triangles[triangle + 2]].sqrMagnitude > 0);
        }

        internal Vector3 RecoveryOffset(int triangle, Vector3 bary)
        {
            if (!rising && lastRelease == 0 && !hasHem)
                return Vector3.zero;
            return remaining[triangles[triangle]] * bary.x + remaining[triangles[triangle + 1]] * bary.y
                 + remaining[triangles[triangle + 2]] * bary.z;
        }

        internal Vector3 ReliefAt(int triangle, Vector3 bary)
        {
            return relief[triangles[triangle]] * bary.x + relief[triangles[triangle + 1]] * bary.y
                 + relief[triangles[triangle + 2]] * bary.z;
        }

        internal void DisposeRelief()
        {
            if (!reliefMesh)
                return;
            if (renderer)
                renderer.sharedMesh = originalMesh;
            recovery.Dispose();
            UnityEngine.Object.Destroy(reliefMesh);
        }

        public void BeginSample(bool withNormals = true)
        {
            generation++;
            worldToLocal = renderer.transform.worldToLocalMatrix;
            sampleNormals = withNormals;
            if (blink != null)
                blinkWeight = renderer.GetBlendShapeWeight(0) * .01f;
        }

        internal int SampleGeneration => generation;

        // Pick and other probes share the position buffers. Even a matching
        // pose cannot reuse them across another BeginSample.
        internal bool MatchesLegSample(int stamp)
        {
            if (stamp != generation || !worldToLocal.Equals(renderer.transform.worldToLocalMatrix))
                return false;
            foreach (int id in legBones)
            {
                if (matrixSample[id] != generation) continue;
                var matrix = worldToLocal * bones[id].localToWorldMatrix * poses[id];
                if (!matrix.Equals(matrices[id])) return false;
            }
            return true;
        }

        ref Matrix4x4 BoneMatrix(int id)
        {
            if (matrixSample[id] != generation)
            {
                matrixSample[id] = generation;
                matrices[id] = worldToLocal * bones[id].localToWorldMatrix * poses[id];
                var a = matrices[id];
                a.m00 = Mathf.Abs(a.m00); a.m01 = Mathf.Abs(a.m01); a.m02 = Mathf.Abs(a.m02);
                a.m10 = Mathf.Abs(a.m10); a.m11 = Mathf.Abs(a.m11); a.m12 = Mathf.Abs(a.m12);
                a.m20 = Mathf.Abs(a.m20); a.m21 = Mathf.Abs(a.m21); a.m22 = Mathf.Abs(a.m22);
                absoluteMatrices[id] = a;
            }
            return ref matrices[id];
        }

        bool Intersects(PickNode node, Ray ray)
        {
            if (node.boneCount == 0) return false;
            // Skinning is a weighted average with non-negative normalized
            // weights, so the union AABB of transformed boxes contains it.
            Vector3 center = node.bounds.center, extents = node.bounds.extents;
            int bone = pickBones[node.boneStart];
            Vector3 c = BoneMatrix(bone).MultiplyPoint3x4(center);
            Vector3 e = absoluteMatrices[bone].MultiplyVector(extents);
            Vector3 min = c - e, max = c + e;
            int end = node.boneStart + node.boneCount;
            for (int k = node.boneStart + 1; k < end; k++)
            {
                bone = pickBones[k];
                c = BoneMatrix(bone).MultiplyPoint3x4(center);
                e = absoluteMatrices[bone].MultiplyVector(extents);
                min = Vector3.Min(min, c - e);
                max = Vector3.Max(max, c + e);
            }
            Bounds bounds = default;
            bounds.SetMinMax(min, max);
            return bounds.IntersectRay(ray);
        }

        public int FindLeaves(Ray ray)
        {
            int top = 0, found = 0;
            pickStack[top++] = 1;
            while (top > 0)
            {
                int i = pickStack[--top];
                if (!Intersects(pickNodes[i], ray)) continue;
                if (i >= leafBase) pickLeaves[found++] = i - leafBase;
                else
                {
                    pickStack[top++] = i * 2 + 1;
                    pickStack[top++] = i * 2;
                }
            }
            return found;
        }

        public int LeafStart(int index) => pickLeaves[index] * LeafSize;
        public int LeafEnd(int start) => Math.Min(start + LeafSize, pickOrder.Length);
        public int TriangleAt(int order) => pickOrder[order];
        Vector3 SurfacePosition(int vertex)
        {
            Vector3 position = rest[vertex];
            if (bodice != null && position.y > 1.03f) position = bodice.Displace(position, bodiceWeights[vertex]);
            if (!hasHem) return position;
            Vector4 p = hemBind[vertex];
            if (Mathf.Abs(p.w) != 1f) return position;
            float offset = p.w < 0 ? hemOffsets.x : hemOffsets.y;
            float ring = hemTop + offset;
            if (ring < 0) return p;
            // Material support is wider than the visible roll during a fresh grab.
            float localRange = .121f + Mathf.Abs(hemGrip.z);
            if (p.y < Mathf.Min(hemTop, ring) - localRange || p.y > ring + localRange) return position;
            int slot = slots[vertex];
            float u = chartU[slot], arc = HosieryStyle.HemArc(p.w, u, hemGrip);
            float hem = ring + hemGrip.z * arc;
            if (hemDamage != null && hemDamage.Count != 0 && hem != hemTop)
            {
                float material = HosieryStyle.MaterialHeight(p.y, hemTop, hem);
                if (p.y > hem) position = p;
                else if (material != p.y)
                {
                    float overlap = HosieryStyle.FoldOverlap(p.y, hemTop, hem);
                    float height = hemDamage.MovingRelief(p, u, material, overlap, reliefAge);
                    Vector2 radial = radialDirections[slot];
                    if (lastRelease > 0)
                        height *= Contact(p, reliefAnchor, radial, StockingDamage.Radial(reliefAnchor).normalized, reliefRadius, lastRelease);
                    height *= Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-.001f, .001f, hem - p.y));
                    position = (Vector3)p + new Vector3(radial.x, 0, radial.y) * height;
                }
            }
            float gather = Mathf.SmoothStep(0, 1, -offset / .24f);
            float welt = HosieryStyle.HemRelief(hem - p.y, p.y, gather, arc, hemGrip.w);
            return position + restNormals[vertex] * (welt + HosieryStyle.RollRelief(p.y, hemTop, hem));
        }

        // Only reskin the three picked vertices after garment simulation.
        // This also follows a hem between two independently moving pins.
        public Vector3 Contact(int triangle, Vector3 bary)
        {
            Vector3 World(int i)
            {
                var p = SurfacePosition(i);
                if (blink != null) p += blink[i]*(renderer.GetBlendShapeWeight(0)*.01f);
                var w = weights[i];
                Vector3 Bone(int id) => bones[id].TransformPoint(poses[id].MultiplyPoint3x4(p));
                Vector3 v = Bone(w.boneIndex0)*w.weight0;
                if (w.weight1 > 0) v += Bone(w.boneIndex1)*w.weight1;
                if (w.weight2 > 0) v += Bone(w.boneIndex2)*w.weight2;
                if (w.weight3 > 0) v += Bone(w.boneIndex3)*w.weight3;
                return v;
            }
            return World(triangles[triangle])*bary.x + World(triangles[triangle+1])*bary.y
                + World(triangles[triangle+2])*bary.z;
        }

        public void SampleTriangle(int triangle)
        {
            Skin(triangles[triangle]);
            Skin(triangles[triangle + 1]);
            Skin(triangles[triangle + 2]);
        }

        internal void Skin(int i)
        {
            if (sampled[i] == generation)
                return;
            sampled[i] = generation;
            var p = SurfacePosition(i);
            if (blink != null)
                p += blink[i] * blinkWeight;
            var w = weights[i];
            ref var matrix = ref BoneMatrix(w.boneIndex0);
            Vector3 position = matrix.MultiplyPoint3x4(p) * w.weight0;
            Vector3 normal = sampleNormals ? matrix.MultiplyVector(restNormals[i]) * w.weight0 : default;
            void Add(int id, float weight)
            {
                ref var m = ref BoneMatrix(id);
                position += m.MultiplyPoint3x4(p) * weight;
                if (sampleNormals) normal += m.MultiplyVector(restNormals[i]) * weight;
            }

            if (w.weight1 > 0)
                Add(w.boneIndex1, w.weight1);
            if (w.weight2 > 0)
                Add(w.boneIndex2, w.weight2);
            if (w.weight3 > 0)
                Add(w.boneIndex3, w.weight3);
            positions[i] = position;
            if (sampleNormals) normals[i] = normal.normalized;
        }
    }

    public struct Hit
    {
        public Part part;
        public bool hit, cloth, hem;
        public GrabRegion region;
        public Vector3 center;
        public Vector3 world, bary;
        public Vector4 bind;
        public int triangle;
    }

    public readonly Part body;
    readonly Part[] parts;
    internal readonly Part hair;
    public readonly Vector4[] bind;
    public readonly Vector2[] uv;
    public readonly Color[] colors;
    public readonly StockingGrid grid;
    public readonly Matrix4x4[] poses;
    public readonly BoneWeight[] weights;
    readonly byte[] mask;
    readonly int width, height;
    public Transform Space => body.renderer.transform;

    public readonly int materialIndex;
    public StockingSurface(Transform root, SkinnedMeshRenderer source = null, TextAsset data = null, int materialIndex = 0, SkinnedMeshRenderer face = null)
    {
        this.materialIndex=materialIndex;
        var bytes = data ? data : Resources.Load<TextAsset>("Stockings/Surface");
        if (!bytes)
            throw new InvalidDataException("Run Tools/Stockings/Bake interaction data");
        using (var reader = new BinaryReader(new MemoryStream(bytes.bytes)))
        {
            if (reader.ReadInt32() != Format) throw new InvalidDataException("Rebake stocking surface");
            width = reader.ReadInt32();
            height = reader.ReadInt32();
            mask = reader.ReadBytes((width * height + 7) / 8);
            body = new Part(reader, root, "body",source);
            parts = face ? new[] {body, new Part(null, root, "face", face)} :
                source ? new[] {body} : new[]
            {
                body,
                hair = new Part(reader, root, "hair"),
                new Part(reader, root, "face"),
                new Part(reader, root, "Lining")
            };
            var mesh = body.renderer.sharedMesh;
            var coords = new List<Vector4>(mesh.vertexCount);
            mesh.GetUVs(2, coords);
            bind = coords.ToArray();
            uv = mesh.uv;
            var tint = mesh.colors32;
            if (bind.Length != mesh.vertexCount || uv.Length != bind.Length || tint.Length != bind.Length)
                throw new InvalidDataException("Missing stocking vertex channels");
            colors = new Color[bind.Length];
            for (int i = 0; i < bind.Length; i++)
                colors[i] = new Color(tint[i].r / 255f, tint[i].g / 255f, 1, 1);

            grid = new StockingGrid(reader, bind, body.triangles);
            body.PrepareRelief(bind);
            poses = body.poses;
            weights = body.weights;
        }
    }

    public Vector3 Point(int tri, Vector3 w, Vector3[] values)
    {
        var ids = body.triangles;
        Vector3 a = values[ids[tri]], b = values[ids[tri+1]], c = values[ids[tri+2]];
        return new Vector3(a.x*w.x + b.x*w.y + c.x*w.z,
                           a.y*w.x + b.y*w.y + c.y*w.z,
                           a.z*w.x + b.z*w.y + c.z*w.z);
    }

    internal bool IsCloth(Vector2 tex)
    {
        int bit = Mathf.FloorToInt(Mathf.Repeat(tex.y, 1) * height) * width + Mathf.FloorToInt(Mathf.Repeat(tex.x, 1) * width);
        return (mask[bit >> 3] & (1 << (bit & 7))) != 0;
    }

    internal static Hit PickNearest(Ray ray, Part[] parts)
    {
        Hit best = default;
        float distance = float.PositiveInfinity;
        foreach (var part in parts)
        {
            if (!part.renderer.isVisible || !part.renderer.bounds.IntersectRay(ray))
                continue;
            part.BeginSample(false);
            var tr = part.renderer.transform;
            Vector3 origin = tr.InverseTransformPoint(ray.origin), dir = tr.InverseTransformVector(ray.direction);
            var ids = part.triangles;
            Ray localRay = new Ray(origin, dir);
            int leaves = part.FindLeaves(localRay);
            for (int leaf = 0; leaf < leaves; leaf++)
            {
                int start = part.LeafStart(leaf), end = part.LeafEnd(start);
                for (int entry = start; entry < end; entry++)
                {
                    int i = part.TriangleAt(entry);
                    part.SampleTriangle(i);
                    int a = ids[i], b = ids[i + 1], c = ids[i + 2];
                    Vector3 p = part.positions[a], e = part.positions[b] - p, f = part.positions[c] - p;
                    Vector3 h = Vector3.Cross(dir, f);
                    float det = Vector3.Dot(e, h);
                    if (Mathf.Abs(det) < 1e-10f)
                        continue;
                    Vector3 s = origin - p;
                    float u = Vector3.Dot(s, h) / det;
                    if (u < 0 || u > 1)
                        continue;
                    Vector3 q = Vector3.Cross(s, e);
                    float v = Vector3.Dot(dir, q) / det;
                    if (v < 0 || u + v > 1)
                        continue;
                    float d = Vector3.Dot(f, q) / det;
                    if (d < 0 || d > distance || (d == distance && (best.part != part || i >= best.triangle)))
                        continue;
                    distance = d;
                    var w = new Vector3(1 - u - v, u, v);
                    best = new Hit
                    {
                        part = part,
                        hit = true,
                        world = ray.GetPoint(d),
                        region = part.regions[i / 3],
                        center = part.centers[i / 3],
                        triangle = i,
                        bary = w
                    };
                }
            }
        }
        return best;
    }

    public Hit Pick(Ray ray, StockingDamage damage, Vector2 hemOffsets = default, Vector4 hemGrip = default)
    {
        var best = PickNearest(ray, parts);
        if (best.part != body) return best;
        var ids = body.triangles;
        int i = best.triangle;
        int a = ids[i], b = ids[i + 1], c = ids[i + 2];
        var w = best.bary;
        Vector4 anchor = bind[a] * w.x + bind[b] * w.y + bind[c] * w.z;
        // Match StockingGrid.Bake exactly. A mixed boundary face has
        // no subdivided cloth triangle, even very close to a leg vertex.
        if (Mathf.Abs(bind[a].w) != 1 || bind[b].w != bind[a].w || bind[c].w != bind[a].w)
            return best;
        Vector2 tex = uv[a] * w.x + uv[b] * w.y + uv[c] * w.z;
        best.bind = anchor;
        best.center = anchor;
        if (!IsCloth(tex)) return best;
        var style = damage.Style;
        float depth = style.HemHeight(anchor.w, hemOffsets) - anchor.y;
        bool cuff = false;
        if (style.HasHem)
        {
            float arc = hemGrip.y * anchor.w > 0 ? HosieryStyle.HemArc(anchor.w, StockingDamage.U(anchor), hemGrip) : 0;
            depth += hemGrip.z * arc;
            // The folded lace takes up less leg height. Test its material
            // courses so the grip follows the fine braid at the bottom.
            float hem = depth + anchor.y;
            float material = HosieryStyle.MaterialHeight(anchor.y, style.Top, hem);
            float drop = Mathf.Max(0, style.Top - hem);
            float foldedGrip = HosieryStyle.FoldWidth(drop) *
                Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.006f, .040f, drop));
            cuff = hem >= 0 && depth >= -.014f &&
                (style.Top - material <= .0645f || depth <= foldedGrip);
        }
        if ((depth >= 0 || cuff) && !damage.Open(anchor))
        {
            best.cloth = depth >= 0;
            best.hem = cuff;
        }
        return best;
    }
}
