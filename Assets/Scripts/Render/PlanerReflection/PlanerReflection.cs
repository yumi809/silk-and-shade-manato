using System;
using System.Collections.Generic;

namespace UnityEngine.Rendering.Universal
{
    [ExecuteAlways]
    public class PlanerReflection : MonoBehaviour
    {
        [Serializable]
        public enum ResolutionMulltiplier { Full, Half, Third, Quarter }

        [Serializable]
        public class PlanarReflectionSettings
        {
            public ResolutionMulltiplier resolutionMultiplier = ResolutionMulltiplier.Full;
            [Range(0, 12)] public float blur = 3.5f;
            public float clipPlaneOffset = 0.07f;
            public LayerMask reflectLayers = -1;
            public string cameraTag = "MainCamera";
            public bool shadows;
            public CameraClearFlags clearFlags;
            public Color backgroundColor = new Color(0, 0, 0, 0);
        }

        public int rendererIndex;
        public PlanarReflectionSettings settings = new PlanarReflectionSettings();
        public GameObject targetPlane;
        public float planeOffset;

        static readonly int TextureId = Shader.PropertyToID("_PlanarReflectionTexture");
        static readonly int FilterId = Shader.PropertyToID("_FloorReflection");
        static readonly int ProjectionId = Shader.PropertyToID("_FloorReflectionVP");

        // Scene views, Game views and cameras rendering into textures may have
        // different projections and sizes within the same editor frame.
        sealed class View
        {
            public readonly Camera camera;
            public readonly UniversalAdditionalCameraData data;
            public RenderTexture texture;

            public View()
            {
                var go = new GameObject("PlanarReflectionCamera") { hideFlags = HideFlags.HideAndDontSave };
                camera = go.AddComponent<Camera>();
                camera.enabled = false;
                camera.cameraType = CameraType.Reflection;
                camera.useOcclusionCulling = false;
                data = go.AddComponent<UniversalAdditionalCameraData>();
                data.requiresColorOption = CameraOverrideOption.Off;
                data.requiresDepthOption = CameraOverrideOption.Off;
            }

            public void Resize(int width, int height)
            {
                if (texture && texture.width == width && texture.height == height && texture.IsCreated())
                    return;

                camera.targetTexture = null;
                CoreUtils.Destroy(texture);
                texture = new RenderTexture(width, height, 24, RenderTextureFormat.RGB111110Float)
                {
                    name = "Planar Reflection Texture",
                    hideFlags = HideFlags.HideAndDontSave,
                    useMipMap = true,
                    autoGenerateMips = false,
                    filterMode = FilterMode.Trilinear,
                    wrapMode = TextureWrapMode.Clamp
                };
                texture.Create();
                camera.targetTexture = texture;
            }

            public void Dispose()
            {
                if (camera)
                {
                    camera.targetTexture = null;
                    CoreUtils.Destroy(camera.gameObject);
                }
                CoreUtils.Destroy(texture);
            }
        }

        readonly Dictionary<Camera, View> views = new Dictionary<Camera, View>();
        readonly List<Camera> expired = new List<Camera>();

        public static bool IsSupport() => QualitySettings.GetQualityLevel() == 0;

        void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += RenderReflection;
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= RenderReflection;
            foreach (var view in views.Values)
                view.Dispose();
            views.Clear();
            expired.Clear();
        }

        View GetView(Camera source)
        {
            foreach (var pair in views)
                if (!pair.Key || !pair.Value.camera)
                    expired.Add(pair.Key);
            foreach (var key in expired)
            {
                views[key].Dispose();
                views.Remove(key);
            }
            expired.Clear();

            if (!views.TryGetValue(source, out var view))
            {
                view = new View();
                views.Add(source, view);
            }

            float scale = UniversalRenderPipeline.asset.renderScale / (1 + (int)settings.resolutionMultiplier);
            float fit = Mathf.Min(scale, 2048f / Mathf.Max(2, Mathf.Max(source.pixelWidth, source.pixelHeight)));
            view.Resize(Mathf.Max(2, Mathf.RoundToInt(source.pixelWidth * fit)),
                        Mathf.Max(2, Mathf.RoundToInt(source.pixelHeight * fit)));
            return view;
        }

        void RenderReflection(ScriptableRenderContext context, Camera source)
        {
            if (source.cameraType == CameraType.Reflection || source.cameraType == CameraType.Preview)
                return;
            if (source.TryGetComponent(out UniversalAdditionalCameraData data) && data.renderType == CameraRenderType.Overlay)
                return;

            bool included = source.cameraType == CameraType.SceneView || string.IsNullOrEmpty(settings.cameraTag)
                            || source.CompareTag(settings.cameraTag);
            Transform plane = targetPlane ? targetPlane.transform : transform;
            Vector3 normal = plane.up;
            Vector3 point = plane.position + normal * planeOffset;
            var cmd = CommandBufferPool.Get("Planar reflection");
            try
            {
                if (!included || Vector3.Dot(source.transform.position - point, normal) <= .0001f ||
                    (source.orthographic && Mathf.Abs(Vector3.Dot(source.transform.forward, normal)) < .0001f))
                {
                    cmd.SetGlobalTexture(TextureId, Texture2D.blackTexture);
                    cmd.SetGlobalVector(FilterId, Vector4.zero);
                    cmd.SetGlobalMatrix(ProjectionId, Matrix4x4.identity);
                    context.ExecuteCommandBuffer(cmd);
                    return;
                }

                View view = GetView(source);
                Camera mirror = view.camera;
                view.data.SetRenderer(rendererIndex);
                view.data.renderShadows = settings.shadows;
                mirror.clearFlags = settings.clearFlags != 0 ? settings.clearFlags : source.clearFlags;
                mirror.backgroundColor = settings.clearFlags != 0 ? settings.backgroundColor : source.backgroundColor;
                mirror.orthographic = source.orthographic;
                mirror.orthographicSize = source.orthographicSize;
                mirror.fieldOfView = source.fieldOfView;
                mirror.aspect = source.aspect;
                mirror.nearClipPlane = source.nearClipPlane;
                mirror.farClipPlane = source.farClipPlane;
                mirror.cullingMask = settings.reflectLayers & source.cullingMask & ~(1 << plane.gameObject.layer);

                Matrix4x4 reflection = ReflectionMatrix(normal, point);
                mirror.transform.SetPositionAndRotation(reflection.MultiplyPoint3x4(source.transform.position),
                    Quaternion.LookRotation(reflection.MultiplyVector(source.transform.forward),
                                            reflection.MultiplyVector(source.transform.up)));
                mirror.worldToCameraMatrix = source.worldToCameraMatrix * reflection;
                Vector3 clipPoint = mirror.worldToCameraMatrix.MultiplyPoint3x4(point + normal * settings.clipPlaneOffset);
                Vector3 clipNormal = mirror.worldToCameraMatrix.MultiplyVector(normal);
                var clip = new Vector4(clipNormal.x, clipNormal.y, clipNormal.z, -Vector3.Dot(clipPoint, clipNormal));
                mirror.projectionMatrix = source.CalculateObliqueMatrix(clip);

                bool inverted = GL.invertCulling;
                try
                {
                    GL.invertCulling = !inverted;
                    UniversalRenderPipeline.RenderSingleCamera(context, mirror);
                }
                finally
                {
                    GL.invertCulling = inverted;
                }

                var texture = view.texture;
                if (settings.blur > 0) cmd.GenerateMips(texture);
                Bind(cmd, texture, mirror.projectionMatrix * mirror.worldToCameraMatrix);
                context.ExecuteCommandBuffer(cmd);
            }
            finally
            {
                CommandBufferPool.Release(cmd);
            }
        }

        void Bind(CommandBuffer cmd,RenderTexture texture,Matrix4x4 projection)
        {
            cmd.SetGlobalTexture(TextureId,texture);
            cmd.SetGlobalMatrix(ProjectionId,projection);
            cmd.SetGlobalVector(FilterId,new Vector4(1f/texture.width,1f/texture.height,
                settings.blur*texture.height/900f,texture.mipmapCount-1));
        }

        static Matrix4x4 ReflectionMatrix(Vector3 normal, Vector3 point)
        {
            var matrix = Matrix4x4.identity;
            Vector3 translation = 2 * Vector3.Dot(normal, point) * normal;
            for (int row = 0; row < 3; row++)
            {
                for (int column = 0; column < 3; column++)
                    matrix[row, column] -= 2 * normal[row] * normal[column];
                matrix[row, 3] = translation[row];
            }
            return matrix;
        }
    }
}
