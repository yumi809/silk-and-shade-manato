using UnityEngine;

/// <summary>放在舞台下独立的角色根节点上。模型和待机动画放在子节点，不绑定衣橱组件。</summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(150)]
public sealed class ShowcaseActor : MonoBehaviour
{
    public Texture2D portrait;
    public string displayName;
    [Min(.1f)] public float height = 1.6f;
    public Animator idleAnimator;
    public Transform head;
    public Renderer[] faceParts;
    Vector3 headAxis;
    MaterialPropertyBlock faceBlock;
    StockingSurface.Part[] pickParts;
    static readonly int HeadForward = Shader.PropertyToID("_HeadForward");
    internal bool CanPause => idleAnimator && idleAnimator.runtimeAnimatorController;
    internal bool Playing => CanPause && idleAnimator.speed > 0;
    internal string Label => string.IsNullOrWhiteSpace(displayName) ? name : displayName;
    internal Quaternion InitialRotation { get; private set; }

    internal void Prepare()
    {
        InitialRotation = transform.localRotation;
        if (head)
        {
            headAxis = head.InverseTransformDirection(transform.forward);
            faceBlock = new MaterialPropertyBlock();
        }
        gameObject.SetActive(false);
    }

    // A standalone showcase has no wardrobe picker. Build the same skinned
    // geometry index on the first zoom and reuse it across character switches.
    internal StockingSurface.Hit Pick(Ray ray)
    {
        if (pickParts == null)
            pickParts = System.Array.ConvertAll(GetComponentsInChildren<SkinnedMeshRenderer>(true),
                skin => new StockingSurface.Part(null, transform, skin.name, skin));
        return StockingSurface.PickNearest(ray, pickParts);
    }

    // Apply the animated head frame after the camera has turned the stage actor.
    void LateUpdate()
    {
        if (!head || faceBlock == null) return;
        var f = head.TransformDirection(headAxis);
        foreach (var part in faceParts)
        {
            part.GetPropertyBlock(faceBlock);
            faceBlock.SetVector(HeadForward, new Vector4(f.x, f.y, f.z, 1));
            part.SetPropertyBlock(faceBlock);
        }
    }

    internal void SetPlaying(bool play)
    {
        if (CanPause) idleAnimator.speed = play ? 1 : 0;
    }
}
