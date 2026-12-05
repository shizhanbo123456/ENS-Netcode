#if !UNITY_2017_1_OR_NEWER
// 非 Unity 平台下的 Vector4 定义。
public struct Vector4
{
    public float x;
    public float y;
    public float z;
    public float w;

    public Vector4(float x, float y, float z, float w)
    {
        this.x = x;
        this.y = y;
        this.z = z;
        this.w = w;
    }
}
#endif
