using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Rebind only the two panels that are connected to the backs of the sleeves.
// The same path is used by the complete garment bake and the ribbon-only bake.
internal static class RibbonRigBake
{
    const float AttachmentZ = -.066f;
    const float FreeZ = -.17f;
    const int SectionCount = 29;

    internal static void Bind(GameObject root, Mesh mesh, List<Transform> bones)
    {
        var space = root.transform.Find("hair");
        if (!space || !mesh || bones == null)
            throw new InvalidDataException("Missing hair mesh or ribbon skeleton");
        var vertices = mesh.vertices;
        var triangles = mesh.triangles;
        var weights = mesh.boneWeights;
        if (weights.Length != vertices.Length)
            throw new InvalidDataException("Ribbon mesh has incomplete skin weights");
        var sides = GarmentBake.RibbonSides(vertices, triangles);
        var transforms = root.GetComponentsInChildren<Transform>(true);
        var changedBones = new HashSet<int>();
        var previousPoses = mesh.bindposes;

        foreach (int side in new[] { 1, -1 })
        {
            string suffix = side > 0 ? "L" : "R";
            int arm = bones.FindIndex(t => t && t.name == "Arm" + suffix);
            if (arm < 0)
                throw new InvalidDataException("Missing ribbon attachment Arm" + suffix);
            var centers = Centerline(vertices, triangles, sides, side);
            var ids = new int[RibbonSimulation.JointCount];
            Transform parent = bones[arm];
            for (int joint = 0; joint < ids.Length; joint++)
            {
                string name = RibbonSimulation.BoneName(suffix, joint);
                int index = bones.FindIndex(t => t && t.name == name);
                Transform bone = index >= 0 ? bones[index] : null;
                // Reuse the existing root/tip after moving the root from Chest
                // to Arm. Looking only below the old parent would duplicate them.
                foreach (var candidate in transforms)
                    if (candidate.name == name)
                    {
                        if (bone && bone != candidate)
                            throw new InvalidDataException("Duplicate ribbon joint: " + name);
                        bone = candidate;
                    }
                if (!bone)
                    bone = new GameObject(name).transform;
                bone.SetParent(parent, false);
                bone.position = space.TransformPoint(centers[joint]);
                bone.rotation = space.rotation;
                bone.localScale = Vector3.one;
                if (index < 0)
                {
                    index = bones.Count;
                    bones.Add(bone);
                }
                ids[joint] = index;
                changedBones.Add(index);
                parent = bone;
            }
            Reweight(vertices, weights, sides, side, centers, ids, arm);
        }

        var poses = new Matrix4x4[bones.Count];
        for (int i = 0; i < poses.Length; i++)
            poses[i] = i < previousPoses.Length && !changedBones.Contains(i) ? previousPoses[i] :
                bones[i].worldToLocalMatrix * space.localToWorldMatrix;
        mesh.boneWeights = weights;
        mesh.bindposes = poses;
    }

    internal static Vector3[] Centerline(Vector3[] vertices, int[] triangles, int[] sides, int side)
    {
        float far = AttachmentZ;
        int count = 0;
        for (int i = 0; i < vertices.Length; i++)
            if (sides[i] == side && vertices[i].z < AttachmentZ)
            {
                far = Mathf.Min(far, vertices[i].z);
                count++;
            }
        if (count < 32 || far > -.30f)
            throw new InvalidDataException("Back ribbon topology changed");
        // A plane just inside the tip intersects the complete end strip instead
        // of selecting a single extreme corner or a duplicated UV vertex.
        far += .005f;
        var samples = new Vector3[SectionCount];
        var arc = new float[SectionCount];
        for (int section = 0; section < samples.Length; section++)
        {
            float z = Mathf.Lerp(AttachmentZ, far, section / (float)(samples.Length - 1));
            Vector3 sum = Vector3.zero;
            float total = 0;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                if (sides[a] != side || sides[b] != side || sides[c] != side)
                    continue;
                Vector3 first = Vector3.zero, second = Vector3.zero;
                int crossings = 0;
                void Edge(Vector3 from, Vector3 to)
                {
                    if ((from.z < z) == (to.z < z))
                        return;
                    Vector3 point = Vector3.LerpUnclamped(from, to, (z - from.z) / (to.z - from.z));
                    if (crossings++ == 0) first = point;
                    else second = point;
                }
                Edge(vertices[a], vertices[b]);
                Edge(vertices[b], vertices[c]);
                Edge(vertices[c], vertices[a]);
                if (crossings != 2)
                    continue;
                float length = Vector3.Distance(first, second);
                sum += (first + second) * (.5f * length);
                total += length;
            }
            if (total < .00001f)
                throw new InvalidDataException("Ribbon section is disconnected at z=" + z);
            samples[section] = sum / total;
            if (section > 0)
                arc[section] = arc[section - 1] + Vector3.Distance(samples[section - 1], samples[section]);
        }

        var centers = new Vector3[RibbonSimulation.JointCount];
        int interval = 0;
        for (int joint = 0; joint < centers.Length; joint++)
        {
            float target = arc[arc.Length - 1] * joint / (centers.Length - 1);
            while (interval < arc.Length - 2 && arc[interval + 1] < target)
                interval++;
            centers[joint] = Vector3.Lerp(samples[interval], samples[interval + 1],
                Mathf.InverseLerp(arc[interval], arc[interval + 1], target));
        }
        return centers;
    }

    internal static void Reweight(Vector3[] vertices, BoneWeight[] weights, int[] sides,
        int side, Vector3[] centers, int[] joints, int arm)
    {
        for (int i = 0; i < vertices.Length; i++)
        {
            Vector3 p = vertices[i];
            // The welded sleeve attachment and every other mesh component retain
            // their existing weights, including hand, hair, and ornament motion.
            if (sides[i] != side || p.z >= AttachmentZ)
                continue;
            int interval = 0;
            while (interval < centers.Length - 2 && p.z < centers[interval + 1].z)
                interval++;
            // z is monotonic along both authored panels, even where they cross
            // the body's centreline. Each widthwise course shares a blend.
            float t = Mathf.InverseLerp(centers[interval].z, centers[interval + 1].z, p.z);
            float free = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(AttachmentZ, FreeZ, p.z));
            weights[i] = Blend(arm, 1 - free, joints[interval], free * (1 - t),
                joints[interval + 1], free * t);
        }
    }

    static BoneWeight Blend(int a, float wa, int b, float wb, int c, float wc)
    {
        // Keep the dominant influence first: region picking reads boneIndex0.
        if (wb > wa) { (a, b) = (b, a); (wa, wb) = (wb, wa); }
        if (wc > wa) { (a, c) = (c, a); (wa, wc) = (wc, wa); }
        if (wc > wb) { (b, c) = (c, b); (wb, wc) = (wc, wb); }
        return new BoneWeight
        {
            boneIndex0 = a, weight0 = wa,
            boneIndex1 = b, weight1 = wb,
            boneIndex2 = c, weight2 = wc
        };
    }
}
