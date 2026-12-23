using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public class miHoYoFeature : ScriptableRendererFeature
{
    public Material material;
    FullscreenPass pass;

    public override void Create()
    {
        pass = new FullscreenPass { renderPassEvent = RenderPassEvent.AfterRenderingSkybox };
        pass.ConfigureInput(ScriptableRenderPassInput.Color);
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        if (material == null) return;
        pass.material = material;
        renderer.EnqueuePass(pass);
    }

    sealed class FullscreenPass : ScriptableRenderPass
    {
        static readonly int TempColor = Shader.PropertyToID("_TempTintTexture");
        static readonly int BlitTexture = Shader.PropertyToID("_BlitTexture");
        static readonly int BlitScaleBias = Shader.PropertyToID("_BlitScaleBias");
        public Material material;

        public override void OnCameraSetup(CommandBuffer cmd, ref RenderingData renderingData)
        {
            var desc = renderingData.cameraData.cameraTargetDescriptor;
            desc.depthBufferBits = 0;
            desc.msaaSamples = 1;
            cmd.GetTemporaryRT(TempColor, desc, FilterMode.Bilinear);
        }

        public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
        {
            var source = renderingData.cameraData.renderer.cameraColorTarget;
            var cmd = CommandBufferPool.Get("miHoYo Post Pass");
            cmd.SetGlobalTexture(BlitTexture, source);
            cmd.SetGlobalVector(BlitScaleBias, new Vector4(1, 1, 0, 0));
            Blit(cmd, source, TempColor, material, 0);
            Blit(cmd, TempColor, source);
            context.ExecuteCommandBuffer(cmd);
            CommandBufferPool.Release(cmd);
        }

        public override void OnCameraCleanup(CommandBuffer cmd) => cmd.ReleaseTemporaryRT(TempColor);
    }
}
