namespace SoftEngine.Core.Modeling;

/// <summary>An undirected edge: the same key whichever end it is named from.</summary>
public readonly record struct EdgeKey
{
    public EdgeKey(int a, int b)
    {
        (A, B) = a <= b ? (a, b) : (b, a);
    }

    public int A { get; }

    public int B { get; }

    public bool Has(int vertex) => A == vertex || B == vertex;

    public int Other(int vertex) => vertex == A ? B : A;
}
