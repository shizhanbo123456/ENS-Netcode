#if !UNITY_2017_1_OR_NEWER
// 非 Unity 平台下的 Vector3 定义。
public struct Vector3
{
    public float x;
    public float y;
    public float z;

    public Vector3(float x, float y, float z)
    {
        this.x = x;
        this.y = y;
        this.z = z;
    }
}
#endif
