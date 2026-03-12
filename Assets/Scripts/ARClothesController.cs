using UnityEngine;

/// <summary>
/// AR 换装主控：接收摄像头画面，驱动 MediaPipe 人体检测，控制衣服尽量跟人物贴合。
/// 衣服根据人体关节点或分割结果贴合身体。
/// </summary>
public class ARClothesController : MonoBehaviour
{
    [Header("Camera")]
    public Camera2Receiver camera2Receiver;

    [Header("Character")]
    [Tooltip("人物根节点")]
    public Transform characterRoot;
    [Tooltip("身体骨骼或用于贴衣服的根节点")]
    public Transform bodyRoot;

    [Header("Clothes")]
    [Tooltip("要贴合人体的衣服物体列表")]
    public Transform[] clothes;

    [Header("Follow settings")]
    [Tooltip("衣服跟随身体的平滑系数 (0~1)")]
    [Range(0f, 1f)]
    public float followSmooth = 0.2f;
    [Tooltip("是否根据人体缩放衣服")]
    public bool scaleClothesWithBody = true;

    private void Update()
    {
        if (characterRoot == null || bodyRoot == null) return;

        // 若有 MediaPipe 结果，由 MediaPipeBodyDriver 驱动 bodyRoot，衣服做平滑跟随以尽量贴合人物
        foreach (Transform cloth in clothes)
        {
            if (cloth == null) continue;
            cloth.position = Vector3.Lerp(cloth.position, bodyRoot.position, followSmooth);
            cloth.rotation = Quaternion.Slerp(cloth.rotation, bodyRoot.rotation, followSmooth);
            if (scaleClothesWithBody)
                cloth.localScale = Vector3.Lerp(cloth.localScale, bodyRoot.lossyScale, followSmooth);
        }
    }

    /// <summary> 由 MediaPipe 结果驱动：设置身体/关节点，衣服会更贴体。 </summary>
    public void SetBodyPose(Vector3 rootPos, Quaternion rootRot, float scale)
    {
        if (bodyRoot != null)
        {
            bodyRoot.position = rootPos;
            bodyRoot.rotation = rootRot;
            bodyRoot.localScale = Vector3.one * scale;
        }
    }
}
