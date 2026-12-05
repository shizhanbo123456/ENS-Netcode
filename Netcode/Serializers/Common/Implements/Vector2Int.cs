#if !UNITY_2017_1_OR_NEWER
// 非 Unity 平台下的 Vector2Int 定义。
public struct Vector2Int
{
    public int x;
    public int y;

    public Vector2Int(int x, int y)
    {
        this.x = x;
        this.y = y;
    }
}
#endif
