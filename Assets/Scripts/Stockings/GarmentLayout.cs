using UnityEngine;

public enum GrabRegion : byte
{
    None,
    FrontHem,
    SideHem,
    BackHem,
    Head,
    Shoulder,
    Arm,
    Hand,
    Leg,
    Shoe,
    Tail,
    Fringe,
    Ornament,
    Sleeve,
    Ribbon,
    Bodice,
    Sash
}

public static class GarmentLayout
{
    public const int Columns = 28, Rows = 7;
    public const float Waist = .955f, Length = .254f;
    public static int Index(int column, int row) => row * Columns + (column + Columns) % Columns;
    public static Vector3 Rest(int column, int row)
    {
        float t = row / (Rows - 1f), a = column * Mathf.PI * 2 / Columns;
        float radius = .104f + .090f * t;
        return new Vector3(Mathf.Sin(a) * radius, Waist - Length * t, .026f + Mathf.Cos(a) * radius);
    }

    public static float Column(Vector3 p) => Mathf.Repeat(Mathf.Atan2(p.x, p.z - .026f) * Columns / (2 * Mathf.PI), Columns);
    public static float Row(Vector3 p) => Mathf.Clamp01((Waist - p.y) / Length) * (Rows - 1);
    public static bool IsSkirt(GrabRegion r) => r == GrabRegion.FrontHem || r == GrabRegion.SideHem || r == GrabRegion.BackHem;
}
