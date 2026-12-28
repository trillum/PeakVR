// Just enough of UnityEngine's maths to run the mod's own code outside the game, with the same conventions:
// left-handed, Y up, angles in degrees.
using System;

namespace UnityEngine;

public static class Mathf
{
    public const float Rad2Deg = 57.29578f, Deg2Rad = 0.017453292f;

    public static float Max(float a, float b) => MathF.Max(a, b);
    public static float Min(float a, float b) => MathF.Min(a, b);
    public static float Abs(float a) => MathF.Abs(a);
    public static float Sqrt(float a) => MathF.Sqrt(a);
    public static float Exp(float a) => MathF.Exp(a);
    public static float Sign(float a) => a >= 0f ? 1f : -1f;
    public static int CeilToInt(float a) => (int)MathF.Ceiling(a);
    public static float Clamp(float v, float min, float max) => v < min ? min : v > max ? max : v;
    public static float Clamp01(float v) => Clamp(v, 0f, 1f);
    public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
    public static float MoveTowards(float a, float b, float most) => Abs(b - a) <= most ? b : a + Sign(b - a) * most;
    public static float Repeat(float t, float length) => Clamp(t - MathF.Floor(t / length) * length, 0f, length);

    public static float DeltaAngle(float a, float b)
    {
        float d = Repeat(b - a, 360f);
        return d > 180f ? d - 360f : d;
    }
}

public struct Vector3
{
    public float x, y, z;

    public Vector3(float x, float y, float z)
    {
        this.x = x;
        this.y = y;
        this.z = z;
    }

    public static Vector3 zero => default;
    public static Vector3 forward => new(0f, 0f, 1f);
    public static Vector3 up => new(0f, 1f, 0f);
    public static Vector3 down => new(0f, -1f, 0f);
    public static Vector3 right => new(1f, 0f, 0f);

    public float sqrMagnitude => x * x + y * y + z * z;
    public float magnitude => MathF.Sqrt(sqrMagnitude);

    public Vector3 normalized
    {
        get
        {
            float m = magnitude;
            return m > 1e-5f ? this / m : default;
        }
    }

    public static Vector3 operator +(Vector3 a, Vector3 b) => new(a.x + b.x, a.y + b.y, a.z + b.z);
    public static Vector3 operator -(Vector3 a, Vector3 b) => new(a.x - b.x, a.y - b.y, a.z - b.z);
    public static Vector3 operator -(Vector3 a) => new(-a.x, -a.y, -a.z);
    public static Vector3 operator *(Vector3 a, float s) => new(a.x * s, a.y * s, a.z * s);
    public static Vector3 operator *(float s, Vector3 a) => a * s;
    public static Vector3 operator /(Vector3 a, float s) => a * (1f / s);

    public static float Dot(Vector3 a, Vector3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
    public static Vector3 Cross(Vector3 a, Vector3 b) => new(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
    public static float Distance(Vector3 a, Vector3 b) => (a - b).magnitude;
    public static Vector3 Lerp(Vector3 a, Vector3 b, float t) => a + (b - a) * Mathf.Clamp01(t);
    public static Vector3 ClampMagnitude(Vector3 v, float most) => v.magnitude > most ? v.normalized * most : v;

    public static Vector3 MoveTowards(Vector3 a, Vector3 b, float most)
    {
        Vector3 d = b - a;
        float length = d.magnitude;
        return length <= most || length < 1e-9f ? b : a + d * (most / length);
    }

    public static Vector3 Slerp(Vector3 a, Vector3 b, float t)
    {
        t = Mathf.Clamp01(t);
        float angle = Angle(a, b), from = a.magnitude, to = b.magnitude;
        if (angle < 0.01f || from < 1e-6f || to < 1e-6f)
            return Lerp(a, b, t);
        Vector3 axis = Cross(a, b);
        if (axis.sqrMagnitude < 1e-10f)
            axis = Cross(a, Mathf.Abs(a.x) < 0.9f ? right : up);
        return Quaternion.AngleAxis(angle * t, axis) * a.normalized * (from + (to - from) * t);
    }

    public static float Angle(Vector3 a, Vector3 b)
    {
        float m = MathF.Sqrt(a.sqrMagnitude * b.sqrMagnitude);
        return m < 1e-15f ? 0f : MathF.Acos(Mathf.Clamp(Dot(a, b) / m, -1f, 1f)) * Mathf.Rad2Deg;
    }

    public static float SignedAngle(Vector3 a, Vector3 b, Vector3 axis) => Angle(a, b) * Mathf.Sign(Dot(axis, Cross(a, b)));

    public static Vector3 ProjectOnPlane(Vector3 v, Vector3 normal)
    {
        float m = normal.sqrMagnitude;
        return m < 1e-12f ? v : v - normal * (Dot(v, normal) / m);
    }

    public override string ToString() => $"({x:0.00}, {y:0.00}, {z:0.00})";
}

public struct Quaternion
{
    public float x, y, z, w;

    public Quaternion(float x, float y, float z, float w)
    {
        this.x = x;
        this.y = y;
        this.z = z;
        this.w = w;
    }

    public static Quaternion identity => new(0f, 0f, 0f, 1f);

    public static Quaternion operator *(Quaternion a, Quaternion b) => new(
        a.w * b.x + a.x * b.w + a.y * b.z - a.z * b.y,
        a.w * b.y + a.y * b.w + a.z * b.x - a.x * b.z,
        a.w * b.z + a.z * b.w + a.x * b.y - a.y * b.x,
        a.w * b.w - a.x * b.x - a.y * b.y - a.z * b.z);

    public static Vector3 operator *(Quaternion q, Vector3 v)
    {
        var u = new Vector3(q.x, q.y, q.z);
        Vector3 t = 2f * Vector3.Cross(u, v);
        return v + q.w * t + Vector3.Cross(u, t);
    }

    public static Quaternion Inverse(Quaternion q) => new(-q.x, -q.y, -q.z, q.w);

    public static float Angle(Quaternion a, Quaternion b)
    {
        float dot = Mathf.Min(Mathf.Abs(a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w), 1f);
        return dot > 0.999999f ? 0f : MathF.Acos(dot) * 2f * Mathf.Rad2Deg;
    }

    public static Quaternion AngleAxis(float degrees, Vector3 axis)
    {
        axis = axis.normalized;
        if (axis.sqrMagnitude < 0.5f)
            return identity;
        float half = degrees * Mathf.Deg2Rad / 2f, s = MathF.Sin(half);
        return new Quaternion(axis.x * s, axis.y * s, axis.z * s, MathF.Cos(half));
    }

    public static Quaternion FromToRotation(Vector3 a, Vector3 b)
    {
        a = a.normalized;
        b = b.normalized;
        float dot = Vector3.Dot(a, b);
        if (dot < -0.999999f)
        {
            Vector3 axis = Vector3.Cross(Vector3.right, a);
            return AngleAxis(180f, axis.sqrMagnitude < 1e-6f ? Vector3.Cross(Vector3.up, a) : axis);
        }
        Vector3 c = Vector3.Cross(a, b);
        return Normalize(new Quaternion(c.x, c.y, c.z, 1f + dot));
    }

    public static Quaternion LookRotation(Vector3 forward, Vector3 up)
    {
        Vector3 f = forward.normalized, r = Vector3.Cross(up, f).normalized;
        if (r.sqrMagnitude < 0.5f)
            return FromToRotation(Vector3.forward, f);
        Vector3 u = Vector3.Cross(f, r);
        float trace = r.x + u.y + f.z;
        if (trace > 0f)
        {
            float s = MathF.Sqrt(trace + 1f) * 2f;
            return new Quaternion((u.z - f.y) / s, (f.x - r.z) / s, (r.y - u.x) / s, s / 4f);
        }
        if (r.x > u.y && r.x > f.z)
        {
            float s = MathF.Sqrt(1f + r.x - u.y - f.z) * 2f;
            return new Quaternion(s / 4f, (u.x + r.y) / s, (f.x + r.z) / s, (u.z - f.y) / s);
        }
        if (u.y > f.z)
        {
            float s = MathF.Sqrt(1f + u.y - r.x - f.z) * 2f;
            return new Quaternion((u.x + r.y) / s, s / 4f, (f.y + u.z) / s, (f.x - r.z) / s);
        }
        else
        {
            float s = MathF.Sqrt(1f + f.z - r.x - u.y) * 2f;
            return new Quaternion((f.x + r.z) / s, (f.y + u.z) / s, s / 4f, (r.y - u.x) / s);
        }
    }

    private static Quaternion Normalize(Quaternion q)
    {
        float m = MathF.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
        return new Quaternion(q.x / m, q.y / m, q.z / m, q.w / m);
    }
}
