#if !UNITY_2017_1_OR_NEWER
// 非 Unity 平台下的 Vector2 定义。
public struct Vector2
{
    public float x;
    public float y;

    public Vector2(float x, float y)
    {
        this.x = x;
        this.y = y;
    }
}
#endif
