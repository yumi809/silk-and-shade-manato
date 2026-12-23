using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// The bodice, collar, and shoulder seams cross two renderers. Sample the original
// weights from both surfaces in the same bind space, before adding garment bones.
internal sealed class BodiceSkinning
{
    const float CellSize = .005f, Sigma = .031f, Radius = 2.5f * Sigma;
    readonly int[] joints;
    readonly float[] weights, average;
    readonly List<Sample> samples;

    sealed class Sample
    {
        public int count;
        public Vector3 position;
        public readonly float[] mix;
        public Sample(int size) { mix = new float[size]; }
    }

    public BodiceSkinning(List<Transform> bones, Mesh body, Mesh hair)
    {
        string[] names = { "Spine", "Chest", "ClavicleR", "ClavicleL", "ArmR", "ArmL", "Neck", "Head" };
        joints = names.Select(name => bones.FindIndex(b => b.name == name)).ToArray();
        weights = new float[bones.Count];
        average = new float[joints.Length];
        var cells = new Dictionary<Vector3Int, Sample>();

        void SampleMesh(Mesh mesh)
        {
            var positions = mesh.vertices;
            var skin = mesh.boneWeights;
            for (int i = 0; i < positions.Length; i++)
            {
                Vector3 p = positions[i];
                if (p.y <= .93f || p.y >= 1.35f || Mathf.Abs(p.x) >= .29f || p.z <= -.14f) continue;
                ReadSkin(skin[i]);
                float total = TorsoWeight();
                if (total <= .001f) continue;
                // UV splits and small decorative panels may contain many coincident vertices.
                var key = Vector3Int.RoundToInt(p / CellSize);
                if (!cells.TryGetValue(key, out Sample sample))
                    cells.Add(key, sample = new Sample(joints.Length));
                sample.position += p;
                sample.count++;
                for (int j = 0; j < joints.Length; j++) sample.mix[j] += weights[joints[j]] / total;
            }
        }

        SampleMesh(body);
        SampleMesh(hair);
        samples = new List<Sample>(cells.Values);
        foreach (var sample in samples)
        {
            sample.position /= sample.count;
            for (int j = 0; j < joints.Length; j++) sample.mix[j] /= sample.count;
        }
        samples.Sort((a, b) => a.position.y.CompareTo(b.position.y));
    }

    void ReadSkin(BoneWeight source)
    {
        Array.Clear(weights, 0, weights.Length);
        weights[source.boneIndex0] += source.weight0;
        weights[source.boneIndex1] += source.weight1;
        weights[source.boneIndex2] += source.weight2;
        weights[source.boneIndex3] += source.weight3;
    }

    float TorsoWeight()
    {
        float total = 0;
        foreach (int joint in joints) total += weights[joint];
        return total;
    }

    static float Fade(float a, float b, float value) =>
        Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, value));

    public void Smooth(Vector3[] positions, BoneWeight[] skin)
    {
        for (int i = 0; i < positions.Length; i++)
        {
            Vector3 p = positions[i];
            float blend = Fade(1.005f, 1.074f, p.y) * (1 - Fade(1.266f, 1.297f, p.y)) *
                (1 - Fade(.165f, .226f, Mathf.Abs(p.x))) * Fade(-.087f, -.025f, p.z);
            if (blend <= 0) continue;
            ReadSkin(skin[i]);
            float part = TorsoWeight();
            if (part <= .001f) continue;
            Array.Clear(average, 0, average.Length);
            float total = 0;
            foreach (var sample in samples)
            {
                if (sample.position.y < p.y - Radius) continue;
                if (sample.position.y > p.y + Radius) break;
                float distance = (sample.position - p).sqrMagnitude;
                if (distance > Radius * Radius) continue;
                float weight = Mathf.Exp(-.5f * distance / (Sigma * Sigma));
                for (int j = 0; j < joints.Length; j++) average[j] += sample.mix[j] * weight;
                total += weight;
            }
            if (total <= 0) continue;
            for (int j = 0; j < joints.Length; j++)
                weights[joints[j]] = Mathf.Lerp(weights[joints[j]], part * average[j] / total, blend);
            skin[i] = StockingSubdivision.NormalizeFour(weights);
        }
    }

    public BoneWeight AddSash(BoneWeight source, int sash, float amount)
    {
        if (amount <= 0) return source;
        ReadSkin(source);
        for (int i = 0; i < weights.Length; i++) weights[i] *= 1 - amount;
        weights[sash] += amount;
        return StockingSubdivision.NormalizeFour(weights);
    }
}
