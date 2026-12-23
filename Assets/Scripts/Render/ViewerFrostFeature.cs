using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public sealed class ViewerFrostFeature : ScriptableRendererFeature
{
    internal static Camera Viewer { get; set; }
    internal static Canvas Overlay { get; set; }

    [SerializeField] Shader blurShader;
    Material blurMaterial;
    FrostPass pass;

    public override void Create()
    {
        Dispose(false);
        if (!blurShader) return;
        blurMaterial = CoreUtils.CreateEngineMaterial(blurShader);
        pass = new FrostPass(blurMaterial)
        {
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing
        };
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData data)
    {
        if (data.cameraData.camera != Viewer || !Overlay || !Overlay.isActiveAndEnabled) return;
        if (pass == null) throw new System.InvalidOperationException("Viewer frosted glass shader is missing.");
        renderer.EnqueuePass(pass);
    }

    protected override void Dispose(bool disposing)
    {
        pass?.Dispose();
        pass = null;
        CoreUtils.Destroy(blurMaterial);
        blurMaterial = null;
    }

    sealed class FrostPass : ScriptableRenderPass
    {
        static readonly int Downsample = Shader.PropertyToID("_ViewerFrostDownsample");
        static readonly int Horizontal = Shader.PropertyToID("_ViewerFrostHorizontal");
        static readonly int DownsampleTexel = Shader.PropertyToID("_ViewerFrostDownsampleTexel");
        static readonly int Backdrop = Shader.PropertyToID("_ViewerFrostBackdrop");
        readonly Material material;
        RenderTexture backdrop;

        public FrostPass(Material material) => this.material = material;

        public override void OnCameraSetup(CommandBuffer cmd, ref RenderingData data)
        {
            var camera = data.cameraData.camera;
            // Use the display resolution so the blur does not grow with URP render scale.
            const float maxEdge = 576f;
            float longest = Mathf.Max(1, Mathf.Max(camera.pixelWidth, camera.pixelHeight));
            float scale = Mathf.Min(1f / 3f, maxEdge / longest);
            int width = Mathf.Max(1, Mathf.RoundToInt(camera.pixelWidth * scale));
            int height = Mathf.Max(1, Mathf.RoundToInt(camera.pixelHeight * scale));
            if (!backdrop || backdrop.width != width || backdrop.height != height)
            {
                Dispose();
                backdrop = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
                {
                    name = "Viewer frosted glass",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.HideAndDontSave
                };
                backdrop.Create();
            }

            var desc = backdrop.descriptor;
            cmd.GetTemporaryRT(Downsample, desc, FilterMode.Bilinear);
            cmd.GetTemporaryRT(Horizontal, desc, FilterMode.Bilinear);
        }

        public override void Execute(ScriptableRenderContext context, ref RenderingData data)
        {
            var source = data.cameraData.renderer.cameraColorTarget;
            var cmd = CommandBufferPool.Get("Viewer frosted glass");
            cmd.SetGlobalVector(DownsampleTexel, new Vector4(1f / backdrop.width, 1f / backdrop.height, 0, 0));
            Blit(cmd, source, Downsample, material, 0);
            Blit(cmd, Downsample, Horizontal, material, 1);
            Blit(cmd, Horizontal, backdrop, material, 2);
            cmd.SetGlobalTexture(Backdrop, backdrop);
            context.ExecuteCommandBuffer(cmd);
            CommandBufferPool.Release(cmd);
        }

        public override void OnCameraCleanup(CommandBuffer cmd)
        {
            cmd.ReleaseTemporaryRT(Downsample);
            cmd.ReleaseTemporaryRT(Horizontal);
        }

        public void Dispose()
        {
            if (!backdrop) return;
            backdrop.Release();
            CoreUtils.Destroy(backdrop);
            backdrop = null;
        }
    }
}
