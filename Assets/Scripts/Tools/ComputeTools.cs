using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;


[ExecuteAlways]
public class ComputeTools : MonoBehaviour
{
    public string lightName = "白天";
    public new Light light;
    public Vector3 lightVector = new Vector3(0.0f, 0.43359f, 0.81641f);
    public bool invertLightVector = false;
    public CharacterLight characterLight;
    [HideInInspector]
    public string paramsStr;
    private void OnValidate()
    {
        characterLight = light?.GetComponent<CharacterLight>();
        // UpdateLightRotation(lightVector);
    }

    private void OnEnable()
    {
        if (light)
            Debug.Log($"Light forward: {light.transform.forward}");

        // UpdateLightRotation(lightVector);
        //Sky
        // Matrix4x4 hlslcc_mtx4x4unity_ObjectToWorld = new Matrix4x4(
        // new Vector4(15.00f, 0.00f, 0.00f, 0.00f),
        // new Vector4(0.00f, -1.78814E-06f, 15.00f, 0.00f),
        // new Vector4(0.00f, -15.00f, -1.78814E-06f, 0.00f),
        // new Vector4(-1.00f, -1.00f, -1.00f, 1.00f)
        // );
        // CalculateModelScaleRotationCenter(hlslcc_mtx4x4unity_ObjectToWorld);
    }

    public void UpdateLightRotation(Vector3 lightDir)
    {
        //根据光照向量计算旋转角度
        Quaternion rotation = Quaternion.LookRotation(invertLightVector ? -lightDir : lightDir);
        Vector3 eulerAngle = rotation.eulerAngles;
        Debug.Log("Euler Angle: " + eulerAngle);

        //设置光照旋转角度
        if (light)
            light.transform.rotation = rotation;
    }


    private void CalculateModelScaleRotationCenter(Matrix4x4 matrixM)
    {
        // 获取模型的缩放值
        Vector3 scale = new Vector3(matrixM.GetColumn(0).magnitude, matrixM.GetColumn(1).magnitude, matrixM.GetColumn(2).magnitude);
        Debug.Log("Scale: " + scale);

        // 获取模型的旋转角度
        Quaternion rotation = matrixM.rotation;
        Vector3 eulerAngle = rotation.eulerAngles;
        Debug.Log("Euler Angle: " + eulerAngle);

        // 获取模型中心的世界坐标
        Vector3 modelCenterWorld = matrixM.GetColumn(3);
        Debug.Log("Model Center World: " + modelCenterWorld);
    }

}
