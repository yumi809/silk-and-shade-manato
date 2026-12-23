using UnityEngine;
using UnityEngine.Rendering;

// Clothing layers of an authored actor: coat, tank top, long trousers.
// The game mesh has nothing under the coat, so the bare torso and the shins
// are separate skinned parts that only appear once a layer comes off. Shorts
// are the last layer: there is nothing further to remove.
[DefaultExecutionOrder(-50)]
public sealed class ActorOutfit : MonoBehaviour
{
    public SkinnedMeshRenderer body, torso, tank, legs, trousers, shorts;
    // Submeshes of the original body mesh that belong to a layer.
    public int[] coatSlots = new int[0], trouserSlots = new int[0];

    public bool Coat { get; private set; } = true;
    public bool Tank { get; private set; } = true;
    public bool Long { get; private set; } = true;
    // Most kits have finished clothes under a coat or cape and nothing more to
    // take off; Manato has a bare torso, a tank top and shorts of his own.
    public bool HasLayers => torso && tank && legs && trousers && shorts;
    public bool Dressed => Coat && Tank && Long;
    public event System.Action Changed;

    SubMeshDescriptor[] full;
    Mesh copy;

    void Awake()
    {
        if (!body || !body.sharedMesh) return;
        copy = Instantiate(body.sharedMesh);   // the asset itself stays untouched
        copy.name = body.sharedMesh.name;
        full = new SubMeshDescriptor[copy.subMeshCount];
        for (int i = 0; i < full.Length; i++) full[i] = copy.GetSubMesh(i);
        body.sharedMesh = copy;
        Apply();
    }

    void OnDestroy() { if (copy) Destroy(copy); }

    public void SetCoat(bool on)
    {
        Coat = on;
        Apply();
    }

    // The tank top is under the coat: taking it off takes the coat off too.
    public void SetTank(bool on)
    {
        Tank = on;
        if (!on) Coat = false;
        Apply();
    }

    public void SetLong(bool on)
    {
        Long = on;
        Apply();
    }

    public void DressUp()
    {
        Coat = Tank = Long = true;
        Apply();
    }

    void Apply()
    {
        if (full == null) return;
        Show(coatSlots, Coat);
        Show(trouserSlots, Coat && Long);
        if (HasLayers)
        {
            torso.enabled = !Coat;
            tank.enabled = !Coat && Tank;
            trousers.enabled = !Coat && Long;
            shorts.enabled = legs.enabled = !Long;
        }
        Changed?.Invoke();
    }

    void Show(int[] slots, bool on)
    {
        var mesh = body.sharedMesh;   // may be the fabric solver's working copy
        foreach (int i in slots)
        {
            var part = full[i];
            if (!on) part.indexCount = 0;
            mesh.SetSubMesh(i, part, MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
        }
    }
}
