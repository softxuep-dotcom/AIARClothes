Java 源码已放在 com/arclothes/camera2/ 下，Unity 打 Android 包时会自动编译，无需 AAR。

注意：Unity 构建 Android 时会使用 com.unity3d.player.UnityPlayer.currentActivity，
Camera2Receiver.Start 中已调用 setActivity，无需额外操作。
