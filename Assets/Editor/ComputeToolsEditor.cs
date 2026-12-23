using UnityEngine;
using UnityEditor;
using UnityEngine.Rendering.Universal;

[CustomEditor(typeof(ComputeTools))]
public class ComputeToolsEditor : Editor
{
    private void OnEnable()
    {
    }

    public override void OnInspectorGUI()
    {
        var tools = target as ComputeTools;
        base.OnInspectorGUI();
        tools.paramsStr = EditorGUILayout.TextArea(tools.paramsStr, GUILayout.Height(200));
        if (GUILayout.Button("Set Params"))
        {
            Debug.Log(tools.paramsStr);
            SetCharacterLightParams();
        }

        serializedObject.ApplyModifiedProperties();
    }


    public void SetCharacterLightParams()
    {
        var tools = target as ComputeTools;
        var characterLight = tools.characterLight;

        if (tools.paramsStr.Equals(string.Empty) || characterLight == null) return;

        var properties = SetMaterialPropertyWindow.ParseProperties(tools.paramsStr);
        foreach (var property in properties)
        {
            var floatValues = property.Value.floatValues;
            switch (property.Value.name)
            {
                case "_ES_CharacterColorTone":
                    characterLight.characterColorTone = floatValues[0];
                    break;
                case "_ES_CharacterMainLightBrightness":
                    characterLight.characterMainLightBrightness = floatValues[0];
                    break;
                case "_ES_CharacterMainLightColor":
                    characterLight.characterMainLightColor = new Color(floatValues[0], floatValues[1], floatValues[2], floatValues.Length == 4 ? floatValues[3] : 1);
                    break;
                case "_ES_CharacterMainLightRatio":
                    characterLight.characterMainLightRatio = floatValues[0];
                    break;
                case "_ES_CharacterPointLightWholeIntensity":
                    characterLight.characterPointLightWholeIntensity = floatValues[0];
                    break;
                case "_ES_CharacterAmbientLightColor":
                    var color = new Color(floatValues[0], floatValues[1], floatValues[2], floatValues.Length == 4 ? floatValues[3] : 1);
                    characterLight.characterAmbientLightColor = color;
                    break;
                case "_ES_CharacterAmbientBrightness":
                    characterLight.characterAmbientBrightness = floatValues[0];
                    break;
                case "_ES_CharacterAmbientLightOn":
                    characterLight.characterAmbientLightOn = floatValues[0] > 0;
                    break;
                case "_ES_CharacterAmbientLightRatio":
                    characterLight.characterAmbientLightRatio = floatValues[0];
                    break;
                case "mhy_AvatarLightDir":
                    characterLight.mhy_AvatarLightDir = new Vector4(floatValues[0], floatValues[1], floatValues[2],floatValues[3]);
                    tools.UpdateLightRotation(characterLight.mhy_AvatarLightDir);
                    break;
                case "mhy_CharacterOverrideLightDir":
                    characterLight.mhy_CharacterOverrideLightDir = new Vector3(floatValues[0], floatValues[1], floatValues[2]);
                    break;
                case "mhy_CharacterOverrideLightDirInShadow":
                    characterLight.mhy_CharacterOverrideLightDirInShadow = new Vector3(floatValues[0], floatValues[1], floatValues[2]);
                    break;
                case "mhy_CharacterPointLightColor":
                    characterLight.mhy_CharacterPointLightColor = new Color(floatValues[0], floatValues[1], floatValues[2], floatValues.Length == 4 ? floatValues[3] : 1);
                    break;

                case "rimIntensity":
                    characterLight.rimIntensity = floatValues[0];
                    break;
                case "_ES_AvatarRimWidth":
                    characterLight.avatarRimWidth = floatValues[0];
                    break;
                case "_ES_AvatarRimWidthScale":
                    characterLight.avatarRimWidthScale = floatValues[0];
                    break;
                case "_ES_AvatarFrontRimColor":
                    characterLight.avatarFrontRimColor = new Color(floatValues[0], floatValues[1], floatValues[2], floatValues.Length == 4 ? floatValues[3] : 1);
                    break;
                case "_ES_AvatarFrontRimIntensity":
                    characterLight.avatarFrontRimIntensity = floatValues[0];
                    break;
                case "_ES_AvatarBackRimColor":
                    characterLight.avatarBackRimColor = new Color(floatValues[0], floatValues[1], floatValues[2], floatValues.Length == 4 ? floatValues[3] : 1);
                    break;
                case "_ES_AvatarBackRimIntensity":
                    characterLight.avatarBackRimIntensity = floatValues[0];
                    break;
                case "_MHYBloomExpossure":
                    characterLight.BloomExpossure = floatValues[0];
                    break;
                case "_MHYBloomIntensity":
                    characterLight.BloomIntensity = floatValues[0];
                    break;
            }
        }
    }
}
