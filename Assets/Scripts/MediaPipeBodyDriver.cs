using UnityEngine;

/// <summary>
/// 使用 MediaPipe Unity 的人体姿态/分割结果驱动 ARClothesController，使衣服尽量跟人物贴合。
/// 需先安装 MediaPipe Unity Plugin: https://github.com/homuler/MediaPipeUnityPlugin
/// 将 Pose 或 Body Segmentation 的输出接到本脚本，再传给 ARClothesController。
/// </summary>
public class MediaPipeBodyDriver : MonoBehaviour
{
    public ARClothesController arClothes;
    [Header("Pose → body mapping")]
    [Tooltip("Pose landmark 索引: 0=Nose, 11=Left shoulder, 12=Right shoulder, 23=Left hip, 24=Right hip")]
    public int rootLandmarkIndex = 23;
    [Tooltip("世界/屏幕空间缩放")]
    public float poseScale = 1f;
    public Vector3 poseOffset = Vector3.zero;

    // 若使用 MediaPipe Pose Landmarks，在此接收并转换
    // 示例：public void OnPoseLandmarks(float[] landmarks) { ... }
    public void ApplyPoseLandmarks(Vector3[] worldLandmarks)
    {
        if (arClothes == null || worldLandmarks == null || worldLandmarks.Length <= rootLandmarkIndex) return;

        Vector3 root = worldLandmarks[rootLandmarkIndex] * poseScale + poseOffset;
        Quaternion rot = Quaternion.identity;
        float scale = poseScale;
        arClothes.SetBodyPose(root, rot, scale);
    }

    /// <summary> 若使用分割 mask，可在此根据 mask 调整衣服顶点或遮罩显示。 </summary>
    public void ApplySegmentationMask(Texture2D mask) { }
}
