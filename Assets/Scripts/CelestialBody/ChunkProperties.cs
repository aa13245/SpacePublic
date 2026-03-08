using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

public class ChunkProperties : MonoBehaviour
{
    public static ChunkProperties Instance { get; private set; }
    private void Awake()
    {
        Instance = this;
        NativeVoxelTable.Init();
        SerializedVoxelTable.Init();
        InitNativeVoxelType();
        for (int i = 0; i < 87480; i++) Indices[i] = i;
    }
    private void OnDestroy()
    {
        NativeVoxelTable.Dispose();
        DisposeNativeVoxelType();
    }

    [field: SerializeField] public ComputeShader TerrainCompute {  get; private set; }
    public GameObject chunkRendererPrefab;
    public Queue<ChunkRenderer> chunckRenderersPool = new();

    public VoxelType[] voxelTypes;
    public NativeArray<VoxelType> NativeVoxelType;

    public VertexAttributeDescriptor[] vertexAttributeDescriptors =
    {
        new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
        new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.Float32, 4),
        new VertexAttributeDescriptor(VertexAttribute.TexCoord2, VertexAttributeFormat.Float32, 2)
    };
    public int[] initializedVoxelIds { get; } = Enumerable.Repeat(-1, 110592).ToArray();
    public int[] Indices { get; private set; } = new int[87480];
    private void InitNativeVoxelType()
    {
        NativeVoxelType = new (voxelTypes.Length, Allocator.Persistent);
        for (int i = 0; i < voxelTypes.Length; i++)
            NativeVoxelType[i] = voxelTypes[i];
    }
    private void DisposeNativeVoxelType()
    {
        NativeVoxelType.Dispose();
    }
    public int MaxThreads { get; } = Environment.ProcessorCount / 2;
    private int activedThreadCounter = 0;
    public int ActivedThreadCounter
    {
        get { return activedThreadCounter; }
    }
    public void AddActivedThreadCount()
    {
        Interlocked.Increment(ref activedThreadCounter);
    }
    public void SubtractActivedThreadCount()
    {
        Interlocked.Decrement(ref activedThreadCounter);
    }
    private int chunkCounter = 0;
    public int ChunkCounter
    {
        get { return chunkCounter; }
    }
    public void AddActivedChunkCounter()
    {
        Interlocked.Increment(ref chunkCounter);
    }
    public RaycastHit[] RayBuffer { get; set; } = new RaycastHit[32];

    public ConcurrentQueue<float[]>[] tempDensities = { new(), new() };
    public float[] GetTempDensities(int densitiesLength)
    {
        int idx;
        if (densitiesLength == 4913) idx = 0;
        else idx = 1;
        float[] arr;
        if (!tempDensities[idx].TryDequeue(out arr))
            arr = new float[densitiesLength];
        return arr;
    }
    public void ReturnTempDensities(float[] arr, int densitiesLength)
    {
        int idx;
        if (densitiesLength == 4913) idx = 0;
        else idx = 1;
        tempDensities[idx].Enqueue(arr);
    }
}


/*
상위 로드 = 하위 27개 언로드
상위 청크 하나 로딩 완료 후 하위 27개 제거

상위 언로드 = 하위 27개 로드
하위 27개 로딩 완료 후 상위 1개 언로드


*/