#if !UNITY_2017_1_OR_NEWER
// 非 Unity 平台下的 Vector4Int 定义。
public struct Vector4Int
{
    public int x;
    public int y;
    public int z;
    public int w;

    public Vector4Int(int x, int y, int z, int w)
    {
        this.x = x;
        this.y = y;
        this.z = z;
        this.w = w;
    }
}
#endif
