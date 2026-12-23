using UnityEngine;

// One artist-friendly calibration baseline with only small per-character
// adjustments. Stored in each renderer's property block, never as global
// state, so the Genshin materials and other characters are unaffected.
internal static class StarRailLookProfile
{
    internal static readonly int Look = Shader.PropertyToID("_SRLook");
    internal static readonly int Detail = Shader.PropertyToID("_SRLookDetail");

    internal static void Apply(Renderer renderer, string id, MaterialPropertyBlock block, float strength)
    {
        var mat = renderer.sharedMaterial;
        if (!mat || !mat.HasProperty(Look)) return;
        bool jingliu = id == "JinLiu";
        bool face = mat.shader.name == "Silk/StarRail/ToonFace";
        bool hair = !face && mat.HasProperty("_TOON_HAIR") && mat.GetFloat("_TOON_HAIR") > 0.5f;
        bool eyes = renderer.name == "Eye";
        Vector4 look, detail;
        if (face)
        {
            look = new Vector4(strength, jingliu ? .85f : .88f, .55f, .63f);
            detail = new Vector4(.76f,.43f,.89f,0);
        }
        else if (hair)
        {
            look = new Vector4(strength, jingliu ? .76f : .88f, jingliu ? .82f : .98f, .64f);
            detail = new Vector4(.99f,.52f,.91f, jingliu ? .82f : 1.08f);
            if (renderer.name == "Hair2") look.w = .62f;
        }
        else if (eyes)
        {
            look = new Vector4(strength,.94f,.70f,.70f);
            detail = new Vector4(.40f,.45f,.80f,0);
        }
        else
        {
            look = new Vector4(strength, jingliu ? .91f : .93f, jingliu ? 1.13f : 1.14f, .70f);
            detail = new Vector4(.90f,.62f,.84f,0);
        }
        renderer.GetPropertyBlock(block);
        block.SetVector(Look,look);
        block.SetVector(Detail,detail);
        renderer.SetPropertyBlock(block);
        block.Clear();
    }
}
