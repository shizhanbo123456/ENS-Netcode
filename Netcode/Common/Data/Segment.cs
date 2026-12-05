public readonly struct Segment
{
    public int StartIndex { get; }
    public int Length { get; }

    public Segment(int startIndex, int length)
    {
        StartIndex = startIndex;
        Length = length;
    }
    public override string ToString()
    {
        return StartIndex + " " + Length;
    }
}