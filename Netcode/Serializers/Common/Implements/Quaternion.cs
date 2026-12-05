#if !UNITY_2017_1_OR_NEWER
// 非 Unity 平台下的四元数定义；字段与构造函数保持与 UnityEngine.Quaternion 一致。
public struct Quaternion
{
    public float x;
    public float y;
    public float z;
    public float w;

    public Quaternion(float x, float y, float z, float w)
    {
        this.x = x;
        this.y = y;
        this.z = z;
        this.w = w;
    }
}
#endif
