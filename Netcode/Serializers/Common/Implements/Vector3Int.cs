#if !UNITY_2017_1_OR_NEWER
// 非 Unity 平台下的 Vector3Int 定义。
public struct Vector3Int
{
    public int x;
    public int y;
    public int z;

    public Vector3Int(int x, int y, int z)
    {
        this.x = x;
        this.y = y;
        this.z = z;
    }
}
#endif
