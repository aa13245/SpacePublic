using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

public class Utils : MonoBehaviour
{
    public static Vector3 RandomDirectionInCone(Vector3 centerDir, float maxAngle, System.Random rng)
    {
        float cosMax = Mathf.Cos(maxAngle * Mathf.Deg2Rad);

        float cosTheta = Mathf.Lerp(cosMax, 1f, (float)rng.NextDouble());
        float sinTheta = Mathf.Sqrt(1f - cosTheta * cosTheta);

        float phi = (float)rng.NextDouble() * Mathf.PI * 2f;

        Vector3 localDir = new Vector3(
            Mathf.Cos(phi) * sinTheta,
            Mathf.Sin(phi) * sinTheta,
            cosTheta
        );

        return Quaternion.FromToRotation(Vector3.forward, centerDir) * localDir;
    }
    public static int Poisson(double lambda, System.Random rng) // Çª¾Æ¼Û ºÐÆ÷
    {
        double L = Math.Exp(-lambda);
        int k = 0;
        double p = 1.0;

        do
        {
            k++;
            p *= rng.NextDouble();
        }
        while (p > L);

        return k - 1;
    }
}
[Serializable]
public struct VoxelType
{
    public Color color;
    public float metallic;
    public float smoothness;
}
[Serializable]
public struct NoiseParams
{
    public float strength;
    public float frequency;
    public float lacunarity;
    public float gain;
    public int octaves;
    public int seed;
}
[Serializable]
public struct PlantType
{
    public Mesh mesh;
    public Material material;
    public GameObject prefab;
    public Vector3 pos;
    public Vector3 rotation;
    public Vector3 scale;
}

public struct PolygonData
{
    public Vector3 vertex1;
    public Vector3 vertex2;
    public Vector3 vertex3;
    public Color color1;
    public Color color2;
    public Color color3;
    public Vector2 uv1;
    public Vector2 uv2;
    public Vector2 uv3;

}
public struct VertexJ
{
    public Vector3 position;
    public Color color;
    public Vector2 uv2;
}
public struct Vertex
{
    public float posX, posY, posZ;
    public float4 color;
    public float uvX, uvY;
}

public class ConcurrentLinkedList<T>
{
    private readonly LinkedList<T> _list;
    private readonly object _lock = new object();
    public ConcurrentLinkedList()
    {
        lock (_lock)
        {
            _list = new LinkedList<T>();
        }
    }
    public ConcurrentLinkedList(IEnumerable<T> collection)
    {
        lock (_lock)
        {
            _list = new LinkedList<T>(collection);
        }
    }
    public void Enqueue(T item)
    {
        lock (_lock)
        {
            _list.AddLast(item);
        }
    }
    public bool TryDequeue(out T item)
    {
        lock (_lock)
        {
            if (_list.Count > 0)
            {
                item = _list.First.Value;
                _list.RemoveFirst();
                return true;
            }
            else
            {
                item = default!;
                return false;
            }
        }
    }
    public T First()
    {
        return _list.First.Value;
    }
    public bool Remove(T item)
    {
        lock (_lock)
        {
            return _list.Remove(item);
        }
    }
    public bool Contains(T item)
    {
        lock (_lock)
        {
            return _list.Contains(item);
        }
    }
    public int Count
    {
        get
        {
            lock (_lock)
            {
                return _list.Count;
            }
        }
    }
    public void Clear()
    {
        lock (_lock)
        {
            _list.Clear();
        }
    }
}

public struct Vector3d
{
    public double x, y, z;

    public Vector3d(double x, double y, double z)
    {
        this.x = x; this.y = y; this.z = z;
    }

    public static Vector3d operator +(Vector3d a, Vector3d b)
        => new Vector3d(a.x + b.x, a.y + b.y, a.z + b.z);
    public static Vector3d operator +(Vector3d a, Vector3 b)
       => new Vector3d(a.x + b.x, a.y + b.y, a.z + b.z);
    public static Vector3d operator -(Vector3d a, Vector3d b)
        => new Vector3d(a.x - b.x, a.y - b.y, a.z - b.z);
    public static Vector3d operator -(Vector3d a, Vector3 b)
    => new Vector3d(a.x - b.x, a.y - b.y, a.z - b.z);
    public static Vector3d operator *(Vector3d a, double d)
    => new Vector3d(a.x * d, a.y * d, a.z * d);
    public static Vector3d operator *(double d, Vector3d a)
    => new Vector3d(a.x * d, a.y * d, a.z * d);

    public double magnitude
        => Math.Sqrt(x * x + y * y + z * z);
    public double sqrMagnitude
       => x * x + y * y + z * z;
    public static double Distance(Vector3d a, Vector3d b)
        => (a - b).magnitude;
    public Vector3d normalized
    {
        get
        {
            double mag = magnitude;
            return new Vector3d(x / mag, y / mag, z / mag);
        }
    }

    public static explicit operator Vector3(Vector3d v)
        => new Vector3((float)v.x, (float)v.y, (float)v.z);
    public static explicit operator Vector3d(Vector3 v)
        => new Vector3d(v.x, v.y, v.z);

    public static Vector3d operator *(Quaternion rotation, Vector3d point)
    {
        float num1 = rotation.x * 2f;
        float num2 = rotation.y * 2f;
        float num3 = rotation.z * 2f;
        float num4 = rotation.x * num1;
        float num5 = rotation.y * num2;
        float num6 = rotation.z * num3;
        float num7 = rotation.x * num2;
        float num8 = rotation.x * num3;
        float num9 = rotation.y * num3;
        float num10 = rotation.w * num1;
        float num11 = rotation.w * num2;
        float num12 = rotation.w * num3;

        Vector3d res;
        res.x = (1.0 - (num5 + num6)) * point.x + (num7 - num12) * point.y + (num8 + num11) * point.z;
        res.y = (num7 + num12) * point.x + (1.0 - (num4 + num6)) * point.y + (num9 - num10) * point.z;
        res.z = (num8 - num11) * point.x + (num9 + num10) * point.y + (1.0 - (num4 + num5)) * point.z;
        return res;
    }

}