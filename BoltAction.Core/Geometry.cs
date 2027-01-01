namespace BoltAction.Core;

/// <summary>A point or direction on the table, in inches. X runs along the long edge, Y down the short edge.</summary>
public readonly record struct Vec2(double X, double Y)
{
    /// <summary>Adds two vectors.</summary>
    public static Vec2 operator +(Vec2 a, Vec2 b) => new(a.X + b.X, a.Y + b.Y);
    /// <summary>The vector from b to a.</summary>
    public static Vec2 operator -(Vec2 a, Vec2 b) => new(a.X - b.X, a.Y - b.Y);
    /// <summary>Makes a vector longer or shorter.</summary>
    public static Vec2 operator *(Vec2 a, double k) => new(a.X * k, a.Y * k);
    /// <summary>Its distance from the origin.</summary>
    public double Length => Math.Sqrt(X * X + Y * Y);
    /// <summary>Its heading in radians: 0 is right, and a quarter turn is down the table.</summary>
    public double Angle => Math.Atan2(Y, X);
    /// <summary>How far it is to another point.</summary>
    public double DistanceTo(Vec2 o) => (this - o).Length;
    /// <summary>A vector from a heading in radians and a length.</summary>
    public static Vec2 FromAngle(double a, double length = 1) => new(Math.Cos(a) * length, Math.Sin(a) * length);
    public override string ToString() => $"({X:0.#}, {Y:0.#})";
}

/// <summary>Plane geometry used for movement, line of sight and arcs.</summary>
public static class Geo
{
    /// <summary>Smallest angle between two headings, 0 to pi.</summary>
    public static double AngleBetween(double a, double b)
    {
        var d = Math.Abs(a - b) % (2 * Math.PI);
        return d > Math.PI ? 2 * Math.PI - d : d;
    }

    /// <summary>Whether a point lies inside a polygon.</summary>
    public static bool Contains(IReadOnlyList<Vec2> poly, Vec2 p)
    {
        var inside = false;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
        {
            if (poly[i].Y > p.Y != poly[j].Y > p.Y &&
                p.X < (poly[j].X - poly[i].X) * (p.Y - poly[i].Y) / (poly[j].Y - poly[i].Y) + poly[i].X)
                inside = !inside;
        }
        return inside;
    }

    /// <summary>The point of a line between a and b that is nearest to p.</summary>
    public static Vec2 ClosestOnSegment(Vec2 p, Vec2 a, Vec2 b)
    {
        var d = b - a;
        var len2 = d.X * d.X + d.Y * d.Y;
        if (len2 < 1e-12) return a;
        var t = Math.Clamp(((p.X - a.X) * d.X + (p.Y - a.Y) * d.Y) / len2, 0, 1);
        return a + d * t;
    }

    /// <summary>The point of the polygon's outline nearest to p (p itself when inside).</summary>
    public static Vec2 ClosestOnPolygon(IReadOnlyList<Vec2> poly, Vec2 p)
    {
        return Contains(poly, p) ? p : ClosestOnEdge(poly, p);
    }

    /// <summary>The point of the polygon's outline nearest to p, also from inside.</summary>
    public static Vec2 ClosestOnEdge(IReadOnlyList<Vec2> poly, Vec2 p)
    {
        var best = poly[0];
        var bestD = double.MaxValue;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
        {
            var c = ClosestOnSegment(p, poly[j], poly[i]);
            var d = c.DistanceTo(p);
            if (d < bestD) { bestD = d; best = c; }
        }
        return best;
    }

    /// <summary>How far a point is from a polygon; 0 when it is inside.</summary>
    public static double Distance(IReadOnlyList<Vec2> poly, Vec2 p) => ClosestOnPolygon(poly, p).DistanceTo(p);

    /// <summary>On which side of the line from a to b the point c lies, by the sign.</summary>
    private static double Cross(Vec2 a, Vec2 b, Vec2 c) => (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);

    /// <summary>Whether the line from a to b crosses the one from c to d.</summary>
    public static bool SegmentsCross(Vec2 a, Vec2 b, Vec2 c, Vec2 d)
    {
        double d1 = Cross(c, d, a), d2 = Cross(c, d, b), d3 = Cross(a, b, c), d4 = Cross(a, b, d);
        return d1 * d2 < 0 && d3 * d4 < 0;
    }

    /// <summary>Whether the segment touches the polygon: crosses its outline or lies inside it.</summary>
    public static bool Intersects(IReadOnlyList<Vec2> poly, Vec2 a, Vec2 b)
    {
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            if (SegmentsCross(a, b, poly[j], poly[i])) return true;
        return Contains(poly, a) || Contains(poly, b);
    }

    /// <summary>How far a point is from the line between a and b.</summary>
    public static double DistanceToSegment(Vec2 p, Vec2 a, Vec2 b) => p.DistanceTo(ClosestOnSegment(p, a, b));

    /// <summary>The average of the corners, which is the middle of a regular shape.</summary>
    public static Vec2 Centroid(IReadOnlyList<Vec2> poly) =>
        new(poly.Average(p => p.X), poly.Average(p => p.Y));

    /// <summary>The corners of a rectangle that is turned by an angle.</summary>
    public static Vec2[] Rectangle(Vec2 centre, double length, double width, double angle)
    {
        var f = Vec2.FromAngle(angle, length / 2);
        var s = Vec2.FromAngle(angle + Math.PI / 2, width / 2);
        return [centre + f + s, centre + f - s, centre - f - s, centre - f + s];
    }
}
