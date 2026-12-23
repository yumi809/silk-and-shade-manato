using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class SkirtSimulation
{
    const int C = GarmentLayout.Columns, R = GarmentLayout.Rows;
    const float Step = 1f / 60;
    struct Link
    {
        public int a, b;
        public float length, compliance, lambda;
    }

    readonly Transform root, hips;
    readonly Transform[] bones = new Transform[C * R];
    readonly Transform[, ] legs = new Transform[2, 3];
    readonly Vector3[] rest = new Vector3[C * R], pos = new Vector3[C * R], prev = new Vector3[C * R], target = new Vector3[C * R];
    readonly Vector3[] guide = new Vector3[C * R];
    readonly Vector3[] drape = new Vector3[C * R];
    readonly Link[] links;
    readonly List<int> pins = new List<int>(4);
    readonly Vector3[] pinned = new Vector3[C * R];
    readonly float[] mass = new float[C * R];
    readonly Vector3 hipOrigin = new Vector3(0, .82f, 0);
    int grab = -1;
    Vector3 start, goal;
    float clock, awake;
    Matrix4x4 lastHip;
    float stillTime;
    Quaternion previousRotation;
    public int Count => pins.Count;
    public bool Held => grab >= 0;

    public Vector3 PinWorld(int i) => root.TransformPoint(pinned[pins[i]]);
    public int PinId(int i) => pins[i];
    static int Id(int i, int j) => GarmentLayout.Index(i, j);
#if UNITY_WEBGL && !UNITY_EDITOR
    [System.Runtime.InteropServices.DllImport("__Internal")]
    static extern int SilkReducedMotion();
#endif

    public SkirtSimulation(Transform root, Dictionary<string, Transform> rig)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        if (SilkReducedMotion()!=0) Wind=0;
#endif
        this.root = root;
        hips = rig["Hips"];
        previousRotation = root.rotation;
        for (int s = 0; s < 2; s++)
        {
            string side = s == 0 ? "L" : "R";
            legs[s, 0] = rig["Thigh" + side];
            legs[s, 1] = rig["Knee" + side];
            legs[s, 2] = rig["Foot" + side];
        }

        for (int j = 0; j < R; j++)
            for (int i = 0; i < C; i++)
            {
                int k = Id(i, j);
                bones[k] = rig["Hem" + k];
                rest[k] = pos[k] = prev[k] = GarmentLayout.Rest(i, j);
            }

        var constraints = new List<Link>();
        void Connect(int a, int b, float compliance)
        {
            constraints.Add(new Link { a = a, b = b, length = Vector3.Distance(rest[a], rest[b]), compliance = compliance / (Step * Step) });
        }

        for (int j = 0; j < R; j++)
            for (int i = 0; i < C; i++)
            {
                int k = Id(i, j);
                Connect(k, Id(i + 1, j), .000039f);
                if (j > 0)
                {
                    Connect(k, Id(i, j - 1), .000009f);
                    Connect(k, Id(i + 1, j - 1), .00036f);
                    Connect(k, Id(i - 1, j - 1), .00036f);
                }

                if (j > 1)
                    Connect(k, Id(i, j - 2), .0026f);
                Connect(k, Id(i + 2, j), .0032f);
            }

        links = constraints.ToArray();
        grid = bones[0].parent;
        leftHand = rig["HandL"];
        rightHand = rig["HandR"];
        Array.Copy(rest,breezy,rest.Length);
        for (int i=0;i<C;i++)
            radial[i] = (rest[i]-new Vector3(0,rest[i].y,.026f)).normalized;
    }

    // Pull the nearest pleat first. A changing bend along each column lets the
    // fabric hang below the fingers instead of rotating a rigid sector at the waist.
    void Spread(int handle, Vector3 destination)
    {
        int rowAtGrip = handle / C;
        Vector3 pivot = target[handle % C];
        Quaternion lift = Quaternion.FromToRotation(target[handle] - pivot, destination - pivot);
        float strength = Mathf.Clamp01(Vector3.Distance(destination, target[handle]) / .19f);
        float span = C * .17f;
        int reach = Mathf.CeilToInt(span);
        for (int offset = -reach; offset <= reach; offset++)
        {
            int column = Id(handle % C + offset, 0);
            float distance = Mathf.Abs(offset) / span;
            float influence = 1 - Mathf.SmoothStep(0, 1, distance);
            if (influence <= 0)
                continue;
            Vector3 radial = target[Id(column,R-1)] - target[column];
            radial.y = 0;
            radial.Normalize();
            Vector3 point = target[column];
            for (int row = 1; row < R; row++)
            {
                int k = Id(column,row);
                float height = Mathf.Clamp01((row-.5f)/rowAtGrip);
                float hanging = Mathf.Max(0,row-rowAtGrip);
                float bend = influence * (.62f + .56f*height) / (1 + .65f*hanging);
                Vector3 segment = target[k]-target[k-C];
                segment = Quaternion.SlerpUnclamped(Quaternion.identity,lift,bend)*segment;
                point += segment;
                float fold = Mathf.Cos(offset*1.85f + height*.6f) * .014f * strength * height;
                Vector3 drape = point + radial*fold - Vector3.up*(.022f*hanging*strength);
                guide[k] += (drape-target[k])*Mathf.Sqrt(influence);
            }
        }
    }

    public void Begin(StockingSurface.Hit hit)
    {
        int col = Mathf.RoundToInt(GarmentLayout.Column(hit.center));
        int row = Mathf.Clamp(Mathf.RoundToInt(GarmentLayout.Row(hit.center)), 2, R - 1);
        grab = Id(col, row);
        pins.Remove(grab);
        goal = start = pos[grab];
        awake = 1.8f;
    }

    public void Drag(Vector3 worldDelta)
    {
        if (!Held)
            return;
        Vector3 delta = root.InverseTransformVector(worldDelta);
        Vector3 waist = target[grab % C];
        Vector3 outward = rest[grab] - new Vector3(0, rest[grab].y, .026f);
        outward.Normalize();
        float lift = Mathf.Clamp01(delta.y / .33f);
        // Sweep the hem around the waist so a vertical drag clears the thigh.
        Vector3 desired = start + delta + outward * (.045f * delta.magnitude + .135f * Mathf.Sin(lift * Mathf.PI * .80f));
        float reach = Vector3.Distance(rest[grab], rest[grab % C]) * 1.04f;
        float radial = Vector3.Dot(desired - waist, outward);
        desired += outward * Mathf.Max(0, .045f - radial);
        goal = waist + Vector3.ClampMagnitude(desired - waist, reach);
    }

    public bool Pin()
    {
        if (!Held || pins.Count >= 4)
            return false;
        stillTime = 0;
        pinned[grab] = goal;
        pins.Add(grab);
        Release();
        return true;
    }

    public void Release()
    {
        grab = -1;
        awake = 2.2f;
    }

    public void Unpin(int id)
    {
        pins.Remove(id);
        stillTime = 0;
        awake = 2.2f;
    }

    public void Clear()
    {
        pins.Clear();
        Release();
    }

    struct Capsule
    {
        readonly Vector3 start, axis;
        readonly float inverseLengthSquared, radius, change;
        public Capsule(Vector3 a, Vector3 b, float r0, float r1)
        {
            start = a;
            axis = b - a;
            radius = r0;
            change = r1 - r0;
            inverseLengthSquared = 1f / Mathf.Max(axis.sqrMagnitude, 1e-7f);
        }

        public void Project(ref Vector3 p)
        {
            float x = p.x - start.x, y = p.y - start.y, z = p.z - start.z;
            float t = Mathf.Clamp01((x * axis.x + y * axis.y + z * axis.z) * inverseLengthSquared);
            float r = radius + change * t;
            x -= t * axis.x;
            y -= t * axis.y;
            z -= t * axis.z;
            float lengthSquared = x * x + y * y + z * z;
            if (lengthSquared >= r * r || lengthSquared < 1e-12f)
                return;
            float push = r / Mathf.Sqrt(lengthSquared) - 1;
            p.x += x * push;
            p.y += y * push;
            p.z += z * push;
        }
    }

    readonly Capsule[] colliders = new Capsule[5];
    readonly Vector3[, ] joints = new Vector3[2, 3];
    void PrepareCollisions()
    {
        for (int s = 0; s < 2; s++)
        {
            for (int j = 0; j < 3; j++)
                joints[s, j] = root.InverseTransformPoint(legs[s, j].position);
            colliders[s * 2] = new Capsule(joints[s, 0], joints[s, 1], .087f, .051f);
            colliders[s * 2 + 1] = new Capsule(joints[s, 1], joints[s, 2], .050f, .032f);
        }

        var hip = (joints[0, 0] + joints[1, 0]) * .5f;
        colliders[4] = new Capsule(hip, hip + Vector3.up * .22f, .128f, .094f);
    }

    void Solve()
    {
        for (int k = 0; k < pos.Length; k++)
        {
            mass[k] = k < C || k == grab || pins.Contains(k) ? 0 : 1;
            Vector3 old = pos[k];
            if (mass[k] == 0)
                pos[k] = k < C ? target[k] : k == grab ? goal : pinned[k];
            else
            {
                float hem = (k / C) / (float)(R-1);
                float recovery = (Held || Count > 0 ? 148 : 54) * Mathf.Lerp(1.2f,.72f,hem);
                pos[k] += (pos[k] - prev[k]) * .909f + ((guide[k] - pos[k]) * recovery + Vector3.down * (1.65f + 1.45f*hem)) * (Step * Step);
            }

            prev[k] = old;
        }

        for (int i = 0; i < links.Length; i++)
            links[i].lambda = 0;
        for (int iteration = 0; iteration < 5; iteration++)
        {
            for (int j = 0; j < links.Length; j++)
            {
                ref Link link = ref links[j];
                int a = link.a, b = link.b;
                ref Vector3 pa = ref pos[a];
                ref Vector3 pb = ref pos[b];
                float x = pb.x - pa.x, y = pb.y - pa.y, z = pb.z - pa.z;
                float length = Mathf.Sqrt(x * x + y * y + z * z);
                if (length < 1e-6f)
                    continue;
                float dl = (link.length - length - link.compliance * link.lambda) / (mass[a] + mass[b] + link.compliance);
                link.lambda += dl;
                float ca = mass[a] * dl / length, cb = mass[b] * dl / length;
                pa.x -= x * ca;
                pa.y -= y * ca;
                pa.z -= z * ca;
                pb.x += x * cb;
                pb.y += y * cb;
                pb.z += z * cb;
            }

            // Project after alternate sweeps and always after the final sweep.
            if ((iteration & 1) == 0)
                for (int k = C; k < pos.Length; k++)
                    for (int j = 0; j < colliders.Length; j++)
                        colliders[j].Project(ref pos[k]);
        }
    }

    // A travelling gust bends the skirt's rest shape. While the skirt is free
    // this costs one damped response per pleat. During a grab the same shape
    // feeds the cloth constraints, with pinned and held nodes still fixed.
    readonly System.Random weather = new System.Random();
    readonly Vector3[] radial = new Vector3[C], sway = new Vector3[C], swaySpeed = new Vector3[C];
    readonly Vector3[] breezy = new Vector3[C*R];
    readonly Transform leftHand, rightHand, grid;
    float gustTime, gustLength, nextGust = .35f, heading, strength, windGain;
    bool movingAir;
    public float Wind { get; set; } = .62f;

    float Range(float lo,float hi) => Mathf.Lerp(lo,hi,(float)weather.NextDouble());

    bool UpdateWind(float dt)
    {
        windGain = Mathf.MoveTowards(windGain,Wind,dt*1.65f);
        if (windGain == 0 && !movingAir) return false;
        gustTime += dt;
        if (gustTime >= nextGust)
        {
            gustTime = 0;
            gustLength = Range(1.65f,3.65f);
            nextGust = gustLength + Range(.65f,3.1f);
            heading = Range(-.84f,.84f) + (weather.Next(2)==0 ? Mathf.PI : 0);
            strength = Range(.55f,1);
        }

        if (!movingAir && gustTime>gustLength+.34f) return false;
        float yaw = heading + .22f*Mathf.Sin(gustTime*2.1f);
        var flow = hips.InverseTransformDirection(new Vector3(Mathf.Cos(yaw),0,Mathf.Sin(yaw)));
        var l = grid.InverseTransformPoint(leftHand.position);
        var r = grid.InverseTransformPoint(rightHand.position);
        bool changed = movingAir;
        movingAir = false;
        for (int i=0;i<C;i++)
        {
            float along = Vector3.Dot(radial[i],flow);
            float t = gustTime - .17f*(along+1);
            float phase = t/Mathf.Max(.01f,gustLength);
            float envelope = Mathf.SmoothStep(0,1,phase/.30f)*(1-Mathf.SmoothStep(0,1,(phase-.41f)/.59f));
            float ripple = Mathf.Sin(6.4f*t + i*(4*Mathf.PI/C));
            float leeward = Mathf.Clamp01(.5f+.5f*along);
            float force = windGain*strength*envelope*(1+.15f*ripple);
            var drift = flow*.020f + radial[i]*(.007f+.015f*leeward)
                + Vector3.up*(.005f+.018f*leeward+.004f*ripple);
            // Limit inward travel on the upwind side and shelter fabric near hands.
            drift += radial[i]*Mathf.Max(0,-.003f-Vector3.Dot(drift,radial[i]));
            var hem = rest[Id(i,R-1)];
            float clearance = Mathf.Min((hem-l).sqrMagnitude,(hem-r).sqrMagnitude);
            force *= Mathf.Lerp(.35f,1,Mathf.InverseLerp(.0064f,.030f,clearance));
            sway[i] = Vector3.SmoothDamp(sway[i],drift*force,ref swaySpeed[i],.19f,.09f,dt);
            if (sway[i].sqrMagnitude < 1e-10f && force == 0)
                sway[i] = swaySpeed[i] = Vector3.zero;
            else
                movingAir = true;
            for (int j=1;j<R;j++)
            {
                float h=j/(float)(R-1);
                int k=Id(i,j);
                breezy[k]=rest[k]+sway[i]*(h*h);
            }
        }
        return changed || movingAir;
    }

    void ApplyShape(Vector3[] shape)
    {
        for (int k=0;k<shape.Length;k++)
        {
            Quaternion bend=Quaternion.identity;
            if (k>=C)
            {
                int above=k-C, below=k+C<shape.Length ? k+C : k;
                bend=Quaternion.FromToRotation(rest[below]-rest[above],shape[below]-shape[above]);
            }
            bones[k].localPosition=shape[k];
            bones[k].localRotation=bend;
        }
    }

    public void SyncRotation() => previousRotation = root.rotation;

    public void Tick(float dt, bool limbActive)
    {
        Quaternion change = Quaternion.Inverse(root.rotation) * previousRotation;
        previousRotation = root.rotation;
        bool turned = Quaternion.Angle(change, Quaternion.identity) > .01f;
        if (turned || limbActive || Held || Count > 0)
            awake = 2.2f;
        bool windChanged=UpdateWind(dt);
        var hipMatrix = root.worldToLocalMatrix * hips.localToWorldMatrix;
        for (int k = 0; k < pos.Length; k++)
        {
            target[k] = hipMatrix.MultiplyPoint3x4(breezy[k] - hipOrigin);
            if (turned && k >= C)
                prev[k] -= Vector3.ClampMagnitude(change * pos[k] - pos[k], .012f) * .24f;
        }

        if (awake <= 0)
        {
            if (windChanged) ApplyShape(breezy);
            Array.Copy(target, pos, pos.Length);
            Array.Copy(target, prev, pos.Length);
            return;
        }

        if (Count > 0 && !windChanged && !Held && !turned && !limbActive && hipMatrix == lastHip)
        {
            stillTime += dt;
            if (stillTime > 1.4f)
                return;
        }
        else
            stillTime = 0;
        lastHip = hipMatrix;
        PrepareCollisions();
        Array.Copy(target, guide, target.Length);
        foreach (int id in pins)
            Spread(id, pinned[id]);
        if (Held)
            Spread(grab, goal);
        clock = Mathf.Min(clock + dt, Step * 5);
        while (clock >= Step)
        {
            Solve();
            clock -= Step;
        }

        awake = Mathf.Max(0, awake - dt);
        float settle = Mathf.SmoothStep(0, 1, Mathf.Clamp01(awake / .45f));
        // Filter displacement across neighbouring pleats before skinning.
        // Preserve the waist, pinned points and the exact point under the hand.
        for (int j = 0; j < R; j++)
            for (int i = 0; i < C; i++)
            {
                int k = Id(i,j);
                drape[k] = pos[k];
                if (j == 0 || k == grab || pins.Contains(k))
                    continue;
                int left = Id(i-1,j), right = Id(i+1,j);
                Vector3 neighbours = (pos[left]-target[left]+pos[right]-target[right])*.5f;
                drape[k] = Vector3.Lerp(pos[k],target[k]+neighbours,.24f);
            }
        var toGrid=hipMatrix.inverse;
        for (int k=0;k<drape.Length;k++)
            drape[k]=Vector3.Lerp(breezy[k],toGrid.MultiplyPoint3x4(drape[k])+hipOrigin,settle);
        ApplyShape(drape);
    }
}
