using System;
using System.Collections;
using System.IO;
using UnityEngine;

internal sealed class ViewerScreenshot : MonoBehaviour
{
#if UNITY_WEBGL && !UNITY_EDITOR
    [System.Runtime.InteropServices.DllImport("__Internal")]
    static extern int SilkDownloadViewerPng(byte[] data, int length, string name);
#endif
    bool capturing;

    public void Save(Canvas overlay, StockingInteraction interaction, Action<bool> complete)
    {
        if (!capturing) StartCoroutine(Capture(overlay, interaction, complete));
    }

    IEnumerator Capture(Canvas overlay, StockingInteraction interaction, Action<bool> complete)
    {
        capturing = true;
        overlay.enabled = false;
        interaction.SuppressGlove(true);
        // Render one complete frame with the overlays disabled, including URP post effects.
        yield return null;
        yield return new WaitForEndOfFrame();
        Texture2D image = null;
        bool saved = false;
        try
        {
            image = ScreenCapture.CaptureScreenshotAsTexture();
            byte[] png = image.EncodeToPNG();
            var viewer = Camera.main ? Camera.main.GetComponent<CameraController>() : null;
            string name = (viewer ? viewer.CurrentCharacter : "Character") + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".png";
#if UNITY_WEBGL && !UNITY_EDITOR
            saved = SilkDownloadViewerPng(png, png.Length, name) == 1;
#else
            string folder = Path.Combine(Application.persistentDataPath, "Screenshots");
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, name);
            File.WriteAllBytes(path, png);
            Debug.Log("Screenshot: " + path);
            saved = true;
#endif
        }
        catch (Exception error)
        {
            Debug.LogException(error);
        }
        finally
        {
            if (image) Destroy(image);
            if (overlay) overlay.enabled = true;
            interaction.SuppressGlove(false);
            capturing = false;
        }
        complete(saved);
    }
}
