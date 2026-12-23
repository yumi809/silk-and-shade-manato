using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// The toon shaders read _CameraDepthTexture during the opaque pass (depth rim
// light). URP 12 copies depth only after opaques unless a pass scheduled before
// them asks for depth, so request it here: this forces the DepthOnly prepass.
public sealed class DepthPrepassFeature : ScriptableRendererFeature
{
    sealed class RequestPass : ScriptableRenderPass
    {
        public RequestPass()
        {
            renderPassEvent = RenderPassEvent.BeforeRenderingOpaques;
            ConfigureInput(ScriptableRenderPassInput.Depth);
        }
        public override void Execute(UnityEngine.Rendering.ScriptableRenderContext context, ref RenderingData renderingData) { }
    }

    RequestPass pass;
    public override void Create() => pass = new RequestPass();
    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData) => renderer.EnqueuePass(pass);
}
