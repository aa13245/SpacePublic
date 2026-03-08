using BurstLibNoise;
using BurstLibNoise.Generator;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using TMPro;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

public class ChunkSystem : MonoBehaviour
{
    private Transform Transform;
    private GameManager gameManager;
    private ChunkProperties chunkProperties;
    public GameObject chunkRendererPrefab;
    public Transform mantle;
    public Transform maxLodChunks;
    private ComputeShader terrainCompute;
    public CelestialBody CelestialBody { get; private set; }

    private readonly int[] lodRadius = {3, 3, 2, 2, 2, 2, 2, 2, 2, 2, 2};
    private readonly int[] scalesByLod = { 1, 3, 9, 27, 81, 243, 729, 2187, 6561, 19683, 59049 };
    private readonly int[] widthsByLod = { 48, 144, 432, 1296, 3888, 11664, 34992, 104976, 314928, 944784, 2834352 };
    private readonly float maxAltitude = 500;
    private List<Vector3Int>[] sortedOffsetsByLOD;
    private float planetRadius;
    public float PlanetRadius
    {
        get { return planetRadius; }
        set
        {
            planetRadius = value;
            // 행성 지름이 3청크 길이보다 넘으면 그 lod를 maxlod로
            for (int i = lodRadius.Length - 1; i >= 0; i--)
                if (planetRadius * 2 >= widthsByLod[i])
                {
                    MaxLOD = Mathf.Max(i, MaxLOD);
                    break;
                }
            InitCollections();
            int loadingRadius = (int)Mathf.Ceil(planetRadius / widthsByLod[MaxLOD]) + 1;
            lodRadius[MaxLOD] = loadingRadius;
            sortedOffsetsByLOD[MaxLOD] = GetSortedOffsetsByRadius(loadingRadius);
        }
    }
    public bool isActivated { get; set; }
    public int MaxLOD { get; set; } = 4;
    private int subCollLOD = 3;
    private int plantsLOD = 2;

    private Vector3Int[] lastChunkCoords;
    private Vector3Int[] playerChunkCoords;
    private List<Vector3Int>[] targetClusterCoords;
    private ConcurrentDictionary<Vector3Int, Cluster>[] loadedClusters;

    private List<(Vector3Int, int)>[] unloadClusterQueue;
    private LinkedList<(Vector3Int, int)>[] tempLoadClusterQueue;
    private ConcurrentLinkedList<(Vector3Int, int)>[] loadClusterQueue; // 마지막 인덱스는 콜라이더 메쉬 큐
    private ConcurrentQueue<(Cluster, int)> computeQueue;

    private ConcurrentLinkedList<(Vector3Int, int)> loadDownLevelQueue;

    private Dictionary<Vector3Int, int> colliderClustersRefCounts;

    private Dictionary<int, List<Vector3Int>> sortedOffsets = new();
    public int GetLoadingQueueCount(int lod)
    {
        return loadClusterQueue[lod].Count;
    }
    private List<Vector3Int> GetSortedOffsetsByRadius(int radius)
    {
        List<Vector3Int> value;
        if (sortedOffsets.TryGetValue(radius, out value))
        {
            return value;
        }
        int lod0Radius = radius;
        List<Vector3Int> targetChunkOffsets = new List<Vector3Int>();
        for (int x = -lod0Radius; x <= lod0Radius; x++)
            for (int y = -lod0Radius; y <= lod0Radius; y++)
                for (int z = -lod0Radius; z <= lod0Radius; z++)
                {
                    Vector3Int offset = new Vector3Int(x, y, z);
                    if (offset.sqrMagnitude <= lod0Radius * lod0Radius)
                        targetChunkOffsets.Add(offset);
                }
        // 거리순 정렬 (우선순위 로딩)
        value = targetChunkOffsets.OrderBy(v => v.sqrMagnitude).ToList();
        sortedOffsets[radius] = value;
        return value;
    }
    public void Init(CelestialBody celestialBody)
    {
        Transform = transform;
        chunkProperties = ChunkProperties.Instance;
        gameManager = GameManager.Instance;
        CelestialBody = celestialBody;
        PlanetRadius = celestialBody.Radius;
        mantle.localScale = new Vector3(celestialBody.MantleRadius * 2, celestialBody.MantleRadius * 2, celestialBody.MantleRadius * 2);
        for (int i = 0; i < sortedOffsetsByLOD[MaxLOD].Count; i++)
        {
            Vector3Int coord = sortedOffsetsByLOD[MaxLOD][i];
            tempLoadClusterQueue[MaxLOD].AddLast((coord, MaxLOD));
            targetClusterCoords[MaxLOD].Add(coord);
        }
        loadClusterQueue[MaxLOD] = new(tempLoadClusterQueue[MaxLOD]);
        ChunkProperties.Instance.AddActivedThreadCount();
        ThreadPool.QueueUserWorkItem(LoadDataThread, true);
        InitCompute();
    }
    private void InitCollections()
    {
        sortedOffsetsByLOD = new List<Vector3Int>[MaxLOD + 1];
        lastChunkCoords = new Vector3Int[Mathf.Max(MaxLOD + 1, 2)];
        playerChunkCoords = new Vector3Int[MaxLOD + 2];
        playerChunkCoords[MaxLOD + 1] = Vector3Int.zero;
        targetClusterCoords = new List<Vector3Int>[MaxLOD + 1];
        loadedClusters = new ConcurrentDictionary<Vector3Int, Cluster>[MaxLOD + 1];
        unloadClusterQueue = new List<(Vector3Int, int)>[MaxLOD + 1];
        tempLoadClusterQueue = new LinkedList<(Vector3Int, int)>[MaxLOD + 1];
        loadClusterQueue = new ConcurrentLinkedList<(Vector3Int, int)>[MaxLOD + 2];
        computeQueue = new();
        loadDownLevelQueue = new();
        colliderClustersRefCounts = new();
        for (int i = 0; i < MaxLOD + 1; i++)
        {
            sortedOffsetsByLOD[i] = GetSortedOffsetsByRadius(lodRadius[i]);
            lastChunkCoords[i] = new Vector3Int(int.MaxValue, int.MaxValue, int.MaxValue);
            targetClusterCoords[i] = new();
            loadedClusters[i] = new();
            unloadClusterQueue[i] = new();
            tempLoadClusterQueue[i] = new();
            loadClusterQueue[i] = new();
        }
        loadClusterQueue[MaxLOD + 1] = new();
    }
    void LateUpdate()
    {
        UpdateChunkLoading();
        UpdateDebug();
    }
    public bool isDebug;
    public void UpdateDebug()
    {
        if (!isDebug) return;
        TMP_Text debugText = UIManager.Instance.DebugText;
        debugText.text = gameManager.ReferenceBody.Name + " | ";
        //if (!isActivated) return;
        for (int i = 0; i < MaxLOD + 1; i++)
        {
            debugText.text += "LOD" + i + " : " + loadedClusters[i].Count + "/" + targetClusterCoords[i].Count + " | ";
        }
        debugText.text += "\nunloadClusterQueue : ";
        for (int i = 0; i < MaxLOD + 1; i++)
        {
            debugText.text += unloadClusterQueue[i].Count + " | ";
        }
        debugText.text += "\nloadDownLevelQueue : " + loadDownLevelQueue.Count;
        debugText.text += "\nActivedThreadCounter : " + chunkProperties.ActivedThreadCounter;
        debugText.text += "\nloadClusterQueue : ";
        for (int i = 0; i < MaxLOD + 2; i++)
        {
            debugText.text += loadClusterQueue[i].Count + " | ";
        }
        debugText.text += "\ncomputeQueue : " + computeQueue.Count;
        debugText.text += "\ncolliderClustersRefCounts : " + colliderClustersRefCounts.Count;
        debugText.text += "\nLocalPos : " + localPos;
        debugText.text += "\nchunkNum : " + chunkProperties.ChunkCounter;
        debugText.text += "\nchunkPool : " + gameManager.ChunksPool.Count;
        float fps = 1f / Time.unscaledDeltaTime;
        debugText.text += "\nfps : " + fps +"\n";
    }
    public void UnloadExeptMaxLOD()
    {
        for (int i = 0; i < MaxLOD + 1; i++)
        {
            loadClusterQueue[i].Clear();
            unloadClusterQueue[i].Clear();
            colliderClustersRefCounts.Clear();
            GameManager.Instance.Player.EntityObject.ClearChunkLoad();
            foreach (var each in loadedClusters[i])
            {
                if (i == 0) DisableColliders(each.Key);
                if (each.Value.status != Cluster.Status.loading)
                {
                    if (i == MaxLOD)
                        each.Value.ActivateRenderers();
                    else
                    {
                        each.Value.DisposeRenderers(true);
                        loadedClusters[i].TryRemove(each.Value.coord, out Cluster cluster);
                    }
                }
            }
        }
        loadClusterQueue[MaxLOD + 1].Clear();
    }
    private Vector3 localPos;
    private void UpdateChunkLoading()
    {
        if (!isActivated)
        {
            UnloadChunks();
            ScheduleComputeShader();
            return;
        }
        // LOD 0 단계별 좌표 확인
        localPos = gameManager.Player.EntityObject.transform.position - transform.position;
        float altitude = localPos.magnitude - planetRadius;
        playerChunkCoords[0] = GetChunkCoord(localPos);
        for (int i = 0; i < MaxLOD; i++)
            playerChunkCoords[i + 1] = GetChunkCoord(playerChunkCoords[i], 3);
        LoadColliderMesh();
        for (int i = 0; i < MaxLOD; i++)
        {
            if (lastChunkCoords[i] == playerChunkCoords[i]) break; // 좌표 변화 없을 시 스킵
            lastChunkCoords[i] = playerChunkCoords[i];
            // 로딩 / 언로딩은 상위LOD레벨 청크 하나를 대체할 수 있도록 27개씩 묶음으로 진행됨
            // 로딩/ 언로딩 계산
            targetClusterCoords[i].Clear();
            unloadClusterQueue[i].Clear();
            tempLoadClusterQueue[i].Clear();
            loadClusterQueue[i].Clear();
            if (altitude - maxAltitude < widthsByLod[i] * lodRadius[i]) // 최대 높이 + 로딩범위 보다 멀어지면 로딩x
            {
                for (int j = 0; j < sortedOffsetsByLOD[i].Count; j++)
                {
                    // 플레이어 주변 로딩 범위
                    Vector3Int coord = sortedOffsetsByLOD[i][j] + playerChunkCoords[i + 1];
                    // 로딩 범위 좌표
                    targetClusterCoords[i].Add(coord);
                    if (!(loadedClusters[i].TryGetValue(coord, out Cluster cluster) && cluster.isRenderer))
                    {
                        // 청크데이터 로딩 큐 (임시)
                        tempLoadClusterQueue[i].AddLast((coord, i));
                    }
                }
                // 청크데이터 로딩 큐
                loadClusterQueue[i] = new(tempLoadClusterQueue[i]);
            }
            foreach (var each in loadedClusters[i])
            {
                if (each.Value.status != Cluster.Status.loading && each.Value.isRenderer && !targetClusterCoords[i].Contains(each.Key))
                    // 언로드 큐
                    unloadClusterQueue[i].Add((each.Key, i));
            }

        }

        UnloadChunks();

        // 청크 로딩 스레드 실행
        int loadQueueCount = loadDownLevelQueue.Count;
        for (int i = 0; i < MaxLOD + 1; i++)
            loadQueueCount += loadClusterQueue[i].Count;
        int newThreadCount = Mathf.Min(loadQueueCount, chunkProperties.MaxThreads - chunkProperties.ActivedThreadCounter);
        for (int i = 0; i < newThreadCount; i++)
        {
            if (gameManager.ChunksPool.Count < 27 * chunkProperties.MaxThreads)
            {
                gameManager.ChunksPool.Enqueue(new Chunk());
            }
            else
            {
                chunkProperties.AddActivedThreadCount();
                ThreadPool.QueueUserWorkItem(LoadDataThread, false);
            }
        }
        if (isActivated) ScheduleComputeShader();
    }
    private List<Vector3Int> tempToAdd = new();
    private List<Vector3Int> tempToRemove = new();
    private bool loadCollEnable;
    private void LoadColliderMesh()
    {
        // 플레이어
        EntityObject entityObject = GameManager.Instance.Player.EntityObject;
        if (entityObject.rb.linearVelocity.magnitude > 300)
        {
            loadCollEnable = false;
            return;
        }
        // 청크 이동 확인
        if (lastChunkCoords[1] != playerChunkCoords[1] || !loadCollEnable)
        {
            loadCollEnable = true;
            Bounds aabb = entityObject.coll.bounds;
            Vector3Int minChunk = GetChunkCoord(aabb.min - entityObject.transform.position + localPos);
            Vector3Int maxChunk = GetChunkCoord(aabb.max - entityObject.transform.position + localPos);
            Vector3Int minClust = GetChunkCoord(minChunk, 3);
            Vector3Int maxClust = GetChunkCoord(maxChunk, 3);
            entityObject.TargetClusterCoords.Clear();
            int padding = 1;
            for (int x = minClust.x - padding; x <= maxClust.x + padding; x++)
                for (int y = minClust.y - padding; y <= maxClust.y + padding; y++)
                    for (int z = minClust.z - padding; z <= maxClust.z + padding; z++)
                    {
                        Vector3Int coord = new Vector3Int(x, y, z);
                        entityObject.TargetClusterCoords.Add(coord);
                        // 로딩범위에 추가
                        if (!entityObject.LoadedClusters.Contains(coord))
                        {
                            tempToAdd.Add(coord);
                            // 로딩
                            if (colliderClustersRefCounts.TryAdd(coord, 1))
                            {
                                loadClusterQueue[MaxLOD + 1].Enqueue((coord, 0));
                            }
                            // 이미 로딩됐을 때 참조 추가
                            else
                                colliderClustersRefCounts[coord]++;
                        }

                    }
            // 로딩범위 밖 언로드
            foreach (var each in entityObject.LoadedClusters)
            {
                if (!entityObject.TargetClusterCoords.Contains(each) && (!loadedClusters[0].TryGetValue(each, out var cluster) || cluster.status != Cluster.Status.loading))
                {
                    tempToRemove.Add(each);
                    // 참조가 없어진 경우
                    if (--colliderClustersRefCounts[each] <= 0)
                    {
                        colliderClustersRefCounts.Remove(each);
                        DisableColliders(each);
                    }
                }
            }
            foreach (var each in tempToAdd)
                entityObject.LoadedClusters.Add(each);
            foreach (var each in tempToRemove)
                entityObject.LoadedClusters.Remove(each);
            tempToAdd.Clear();
            tempToRemove.Clear();

        }
    }
    public void BlockNoclip()
    {
        if (CelestialBody.Id == 0) return;
        // 플레이어
        EntityObject entityObject = GameManager.Instance.Player.EntityObject;
        Transform tf = entityObject.transform;
        Vector3 bottomDir = (Transform.position - tf.position).normalized;
        // 행성 방향으로 ray 발사, 밑에 LOD0 콜라이더가 없다면
        if (!Physics.Raycast(tf.position, bottomDir, Vector3.Distance(tf.position, Transform.position), 1 << LayerMask.NameToLayer("LOD0")))
        {
            entityObject.rb.excludeLayers &= ~(1 << LayerMask.NameToLayer("Chunk"));
            // 위에 LOD0이 로딩되었다면
            if (Physics.Raycast(Transform.position + -bottomDir * (maxAltitude + PlanetRadius), bottomDir, out RaycastHit hitInfo, maxAltitude + PlanetRadius, 1 << LayerMask.NameToLayer("LOD0")))
            {
                // 위로 이동
                entityObject.rb.MovePosition(entityObject.rb.position + hitInfo.point - tf.position);
            }
        }
        else
        {
            entityObject.rb.excludeLayers |= 1 << LayerMask.NameToLayer("Chunk");
        }
    }

    protected bool isRunning = true;
    // 청크 객체 생성 / 데이터 로드(예정)
    private void LoadDataThread(object _isInitThread) // **메인 스레드 아님**
    {
        bool isInitThread = (bool)_isInitThread;
        (Vector3Int, int) coord;
        Cluster cluster = null;
        while (isRunning)
        {
            if (gameManager.ChunksPool.Count < 27 * chunkProperties.MaxThreads)
            {
                if (isInitThread)
                {
                    Thread.Sleep(10);
                    continue;
                }
                else
                {
                    chunkProperties.SubtractActivedThreadCount();
                    return;
                }
            }
            bool end = true;
            if ((computeQueue.Count < 10 && chunkProperties.ActivedThreadCounter < chunkProperties.MaxThreads) || isInitThread)
            {
                // 콜라이더 메쉬 큐
                if (loadClusterQueue[MaxLOD + 1].TryDequeue(out coord))
                {
                    if (loadedClusters[coord.Item2].TryAdd(coord.Item1, gameManager.ClustersPool.TryDequeue(out cluster) ? cluster : new Cluster(out cluster)))
                    {
                        if (!cluster.Init(coord.Item1, coord.Item2, this)) 
                            return;
                        cluster.isCollider = true;
                        computeQueue.Enqueue((cluster, MaxLOD + 1));
                    }
                    // 렌더링용 메쉬가 이미 있는 경우
                    else if (loadedClusters[0].TryGetValue(coord.Item1, out cluster) && cluster.isRenderer && !cluster.isCollider)
                    {
                        cluster.isCollider = true;
                        computeQueue.Enqueue((cluster, MaxLOD + 1));
                    }
                    end = false;
                }
                else if (loadDownLevelQueue.TryDequeue(out coord))
                {
                    InitChunk(coord);
                    end = false;
                }
                // 렌더링 메쉬 큐
                else
                {
                    for (int i = MaxLOD; i >= 0; i--)
                    {
                        if (loadClusterQueue[i].TryDequeue(out coord))
                        {
                            if (loadedClusters[coord.Item2].TryAdd(coord.Item1, gameManager.ClustersPool.TryDequeue(out cluster) ? cluster : new Cluster(out cluster)))
                            {
                                if (!cluster.Init(coord.Item1, coord.Item2, this)) return;
                                cluster.isRenderer = true;
                                computeQueue.Enqueue((cluster, coord.Item2));
                            }
                            // 콜라이더용 메쉬가 이미 있는 경우
                            else if (i == 0 && loadedClusters[0].TryGetValue(coord.Item1, out cluster) && cluster.isCollider && !cluster.isRenderer)
                            {
                                cluster.isRenderer = true;
                                computeQueue.Enqueue((cluster, coord.Item2));
                            }
                            end = false;
                            break;
                        }
                    }
                }
            }
            if (end)
            {
                chunkProperties.SubtractActivedThreadCount();
                return;
            }
        }
    }
    // 노이즈 지형 생성 & 마칭큐브 컴퓨트 예약
    private (Cluster, int) loadingCluster;
    private bool isComputeScheduled;
    private bool isRequested;
    private AsyncGPUReadbackRequest densitiesReq;
    private AsyncGPUReadbackRequest voxelIdsReq;
    private AsyncGPUReadbackRequest[] verticesReq = new AsyncGPUReadbackRequest[27];
    private AsyncGPUReadbackRequest outputDataReq;
    private void ScheduleComputeShader()
    {
        if (isComputeScheduled )
        {
            if (isActivated)
            {

            }
            Cluster cluster = loadingCluster.Item1;
            if (cluster == null)
            {
                isComputeScheduled = false;
                return;
            }

            if (!isRequested)
            {
                if (!densitiesReq.done || !voxelIdsReq.done || !outputDataReq.done) return;
                if (densitiesReq.hasError || voxelIdsReq.hasError || outputDataReq.hasError)
                {
                    isComputeScheduled = false;
                    isRequested = false;
                    return;
                }
                outputDataReq.GetData<OutputData>().CopyTo(outputData);
                cluster.GetData(densitiesReq, voxelIdsReq);
                for (int i = 0; i < 27; i++)
                {
                    if (outputData[i].vertexCounter == 0) continue;
                    verticesReq[i] = AsyncGPUReadback.Request(verticesBuffer,
                        outputData[i].vertexCounter * verticesBuffer.stride, 87480 * i * verticesBuffer.stride);
                }
                isRequested = true;
            }

            for (int i = 0; i < 27; i++)
            {
                if (outputData[i].vertexCounter != 0)
                {
                    if (!verticesReq[i].done) return;
                    else if (verticesReq[i].hasError)
                    {
                        isComputeScheduled = false;
                        isRequested = false;
                        return;
                    }
                }
            }
            isRequested = false;

            for (int i = 0; i < 27; i++)
            {
                Chunk chunk = cluster.chunks[i];
                chunk.vertexLength = outputData[i].vertexCounter;
                bool hasAir = (outputData[i].chunkFlags & 1) != 0;
                bool hasGround = (outputData[i].chunkFlags & 2) != 0;
                chunk.isEmpty = hasAir ^ hasGround;
            }
            // 완료 시
            // (콜라이더 메쉬)
            if ((loadingCluster.Item2 == MaxLOD + 1) && colliderClustersRefCounts.ContainsKey(cluster.coord) && isActivated)
            {
                cluster.status = Cluster.Status.loaded;
                cluster.isCollider = true;
                LoadCluster(verticesReq, cluster, true);
            }
            // 범위 안 
            else if (targetClusterCoords[cluster.lod].Contains(cluster.coord) && (isActivated || cluster.lod == MaxLOD))
            {
                cluster.status = Cluster.Status.loaded;
                cluster.isRenderer = true;
                LoadCluster(verticesReq, cluster, false);
            }
            // 범위 밖 (취소)
            else
            {
                if(loadedClusters[cluster.lod].TryRemove(cluster.coord, out cluster))
                    cluster.DisposeRenderers();
            }
            computeQueue.TryDequeue(out loadingCluster);
        }
        // 예약
        if (computeQueue.TryPeek(out loadingCluster))
        {
            Cluster cluster = loadingCluster.Item1;
            // 취소 확인
            if (!loadedClusters[cluster.lod].TryGetValue(cluster.coord, out cluster))
            {
                computeQueue.TryDequeue(out loadingCluster);
                ScheduleComputeShader();
                return;
            }
            if (cluster.status == Cluster.Status.loading)
            {
                isComputeScheduled = true;

                densitiesBuffer.SetData(cluster.densities);
                outputDataBuffer.SetData(initializedOutputData);
                inputParamsBuffer.SetData(cluster.GetParams());
                voxelIdsBuffer.SetData(cluster.voxelIds);
                // Y가 클러스터의 청크 개수임
                terrainCompute.Dispatch(terrainCompute.FindKernel("Noise"), 27, 27, 1);
                terrainCompute.Dispatch(terrainCompute.FindKernel("MarchCubes"), cluster.lod == 0 ? 32 : 46, 27, 1);
                densitiesReq = AsyncGPUReadback.Request(densitiesBuffer);
                voxelIdsReq = AsyncGPUReadback.Request(voxelIdsBuffer);
                outputDataReq = AsyncGPUReadback.Request(outputDataBuffer);
            }
            // 콜라이더 메쉬가 이미 있는 경우
            else if (cluster.status == Cluster.Status.rendered && !cluster.isRendererEnabled)
            {
                cluster.ActivateRenderers();
                // 상위LOD 청크 OFF
                (Vector3Int, int) highLevelChunkCoord = (cluster.coord, cluster.lod + 1);
                if (TryGetChunk(highLevelChunkCoord, out Chunk highLevelChunk))// && highLevelChunk.status == Chunk.Status.Activated)
                    highLevelChunk.DisableRnederer();

                isComputeScheduled = false;
                computeQueue.TryDequeue(out loadingCluster);
                ScheduleComputeShader();
            }
            // 렌더링 메쉬가 이미 있는 경우
            else if (cluster.status == Cluster.Status.rendered && !cluster.isColliderEnabled)
            {
                cluster.ActivateColliders();

                isComputeScheduled = false;
                computeQueue.TryDequeue(out loadingCluster);
                ScheduleComputeShader();
            }
            else
                computeQueue.TryDequeue(out loadingCluster);
        }
        else
        {
            isComputeScheduled = false;
        }
    }
    // 청크 메쉬 생성
    private void LoadCluster(AsyncGPUReadbackRequest[] verticesReq, Cluster cluster, bool rendOrCall)
    {
        cluster.Generate(verticesReq);
        if (cluster.lod == plantsLOD && CelestialBody.PlantsDensity != 0f)
        {
            if (PlantsLoadingQueue.Count == 0)
                StartCoroutine(GeneratePlants());
            PlantsLoadingQueue.AddLast(cluster);
        }
        if (rendOrCall)
        {
            cluster.ActivateColliders();
        }
        else
        {
            cluster.ActivateRenderers();
            // 상위LOD 청크 OFF
            (Vector3Int, int) highLevelChunkCoord = (cluster.coord, cluster.lod + 1);
            if (cluster.lod != MaxLOD && TryGetChunk(highLevelChunkCoord, out Chunk highLevelChunk))
            {
                highLevelChunk.DisableRnederer();
            }
        }
    }
    public LinkedList<Cluster> PlantsLoadingQueue { get; } = new();
    private IEnumerator GeneratePlants()
    {
        yield return null;
        while (PlantsLoadingQueue.Count > 0)
        {
            Cluster cluster = PlantsLoadingQueue.First();
            foreach (Chunk chunk in cluster.chunks)
            {
                if (!isActivated)
                {
                    PlantsLoadingQueue.Clear();
                    yield break;
                }
                cluster.isPlantsLoading = true;
                if (cluster.status == Cluster.Status.rendered)
                {
                    if (chunk.chunkRenderer != null)
                    {
                        chunk.GeneratePlants(cluster.plants);
                        yield return null;
                    }
                }
                else // 중간에 cluster가 unload됨
                    break;
            }
            cluster.isPlantsLoading = false;
            if (PlantsLoadingQueue.Count > 0 && PlantsLoadingQueue.First() == cluster)
                PlantsLoadingQueue.RemoveFirst();
        }
    }
    private void UnloadChunks()
    {
        for (int i = 0; i < MaxLOD + 1; i++)
        {
            if (unloadClusterQueue[i].Count > 0)
            {
                (Vector3Int, int) coord = unloadClusterQueue[i][0];
                unloadClusterQueue[i].RemoveAt(0);
                Cluster cluster;
                if (!loadedClusters[coord.Item2].TryGetValue(coord.Item1, out cluster)) return;

                // 로딩 완료된 클러스터
                if (cluster.isRendererEnabled)
                {
                    if (coord.Item2 == MaxLOD)
                        cluster.DisposeRenderers();
                    // 저해상도 청크가 로딩돼있을 때
                    else if (TryGetChunk((coord.Item1, coord.Item2 + 1), out Chunk highLevelChunk) )
                        //&& highLevelChunk.status == Chunk.Status.Disabled)
                    {
                        cluster.DisposeRenderers();
                        // 상위LOD 청크 ON
                        highLevelChunk.ActivateRenderer();
                    }
                    else if (coord.Item2 == MaxLOD - 1)
                    {
                        cluster.DisposeRenderers();
                    }
                    // 없을 땐, 로딩 대기에 추가
                    else
                    {
                        loadDownLevelQueue.Enqueue((coord.Item1, coord.Item2 + 1));
                    }
                }
                else
                {
                    cluster.DisposeRenderers();
                    // 로딩 대기열 취소
                    //loadClusterQueue.Remove((coord, i));
                    // 하위 27개 범위들의 나에 대한 대기 취소
                    //Vector3Int centerCoordOfLow = coord.Item1 * 3;
                    //for (int x = -1; x < 2; x++)
                    //    for (int y = -1; y < 2; y++)
                    //        for (int z = -1; z < 2; z++)
                    //        {
                    //            if (coord.Item2 != 0)
                    //            {
                    //                loadDownLevelQueue.Remove((centerCoordOfLow + new Vector3Int(x, y, z), coord.Item2));
                    //                renderDownLevelQueue.Remove((centerCoordOfLow + new Vector3Int(x, y, z), coord.Item2));
                    //            }
                    //        }
                }

                if (!cluster.isCollider)
                {
                    loadedClusters[coord.Item2].TryRemove(coord.Item1, out cluster);
                    cluster.DisposeCluster();
                }
                // 한프레임에 한 클러스터
                return;
            }
        }
    }
    private void DisableColliders(Vector3Int coord)
    {
        Cluster cluster;
        loadClusterQueue[MaxLOD + 1].Remove((coord, 0));
        if (loadedClusters[0].TryGetValue(coord, out cluster))
        {
            cluster.DisposeColliders();
            if (!cluster.isRenderer)
            {
                loadedClusters[0].TryRemove(coord, out cluster);
                cluster.DisposeCluster();
            }
        }
    }
    private Vector3Int GetChunkCoord(Vector3 position, int unifyNum = 16)
    {
        return new Vector3Int(GetCoord(position.x, unifyNum),GetCoord(position.y, unifyNum),GetCoord(position.z, unifyNum));
    }
    private int GetCoord(float pos, int chunkWidth)
    {
        int absPos = pos >= 0 ? (int)pos : -(int)pos;
        int index = (absPos + chunkWidth / 2) / chunkWidth;
        return pos >= 0 ? index : -index;
    }
    private bool TryGetChunk((Vector3Int, int) coord, out Chunk chunk)
    {
        if (loadedClusters[coord.Item2].TryGetValue(GetChunkCoord(coord.Item1, 3), out Cluster cluster))
        {
            Vector3Int v = new Vector3Int((coord.Item1.x + 1) % 3, (coord.Item1.y + 1) % 3, (coord.Item1.z + 1) % 3);
            v = new Vector3Int(v.x < 0 ? v.x += 3 : v.x, v.y < 0 ? v.y += 3 : v.y, v.z < 0 ? v.z += 3 : v.z);
            chunk = cluster.chunks[v.z + v.y * 3 + v.x * 9];
            return true;
        }
        else
        {
            chunk = null;
            return false;
        }
    }
    private Chunk InitChunk((Vector3Int, int) coord)
    {
        Chunk chunk;
        if (!gameManager.ChunksPool.TryDequeue(out chunk))
            chunk = new Chunk();
        chunk.Init(coord.Item2 == 0 ? false : true, coord.Item1, coord.Item2, scalesByLod[coord.Item2], this);
        chunk.LoadData();
        return chunk;
    }
    
    public struct InputParams
    {
        public InputParams(int scale, float4 chunkPos, int addBorder)
        {
            this.scale = scale; this.chunkPos = chunkPos; this.addBorder = addBorder;
        }
        int scale;
        float4 chunkPos;
        int addBorder;
    }
    private InputParams[] inputParams = new InputParams[27];

    private ComputeBuffer cornersBuffer;
    private ComputeBuffer cornerIndexMapBuffer;
    private ComputeBuffer edgesBuffer;
    private ComputeBuffer trianglesBuffer;
    private ComputeBuffer voxelTypesBuffer;

    private ComputeBuffer noiseParamsBuffer;
    private ComputeBuffer inputParamsBuffer;

    public struct OutputData
    {
        public int chunkFlags;
        public int vertexCounter;
        public int debug;
    }
    private ComputeBuffer outputDataBuffer;
    private OutputData[] outputData = new OutputData[27];
    private OutputData[] initializedOutputData = new OutputData[27];

    private ComputeBuffer densitiesBuffer;
    private ComputeBuffer voxelIdsBuffer;

    private ComputeBuffer verticesBuffer;
    private Vertex[] vertices = new Vertex[2361960]; // 87480 * 27 = 2361960


    NativeArray<ModuleData> noiseModules;
    NativeArray<float> strengths;
    private void InitCompute()
    {
        terrainCompute = Instantiate(chunkProperties.TerrainCompute);

        int noiseKernel = terrainCompute.FindKernel("Noise");
        int marchCubesKernel = terrainCompute.FindKernel("MarchCubes");

        terrainCompute.SetInt("celestialBodyId", CelestialBody.Id);
        terrainCompute.SetFloat("celestialBodyDiameter", CelestialBody.Radius * 2);

        cornersBuffer = new ComputeBuffer(SerializedVoxelTable.Corners.Length, Marshal.SizeOf<float4>());
        terrainCompute.SetBuffer(marchCubesKernel, "corners", cornersBuffer);
        cornersBuffer.SetData(SerializedVoxelTable.Corners);

        cornerIndexMapBuffer = new ComputeBuffer(SerializedVoxelTable.CornerIndexMap.Length, sizeof(int));
        terrainCompute.SetBuffer(marchCubesKernel, "cornerIndexMap", cornerIndexMapBuffer);
        cornerIndexMapBuffer.SetData(SerializedVoxelTable.CornerIndexMap);

        edgesBuffer = new ComputeBuffer(SerializedVoxelTable.Edges.Length, Marshal.SizeOf<float4>());
        terrainCompute.SetBuffer(marchCubesKernel, "edges", edgesBuffer);
        edgesBuffer.SetData(SerializedVoxelTable.Edges);

        trianglesBuffer = new ComputeBuffer(SerializedVoxelTable.Triangles.Length, sizeof(int));
        terrainCompute.SetBuffer(marchCubesKernel, "triangles", trianglesBuffer);
        trianglesBuffer.SetData(SerializedVoxelTable.Triangles);

        voxelTypesBuffer = new ComputeBuffer(chunkProperties.voxelTypes.Length, Marshal.SizeOf<VoxelType>());
        terrainCompute.SetBuffer(marchCubesKernel, "voxelTypes", voxelTypesBuffer);
        voxelTypesBuffer.SetData(chunkProperties.voxelTypes);

        noiseParamsBuffer = new ComputeBuffer(CelestialBody.NoiseParams.Length, Marshal.SizeOf<NoiseParams>());
        terrainCompute.SetBuffer(noiseKernel, "noiseParams", noiseParamsBuffer);
        noiseParamsBuffer.SetData(CelestialBody.NoiseParams);

        inputParamsBuffer = new ComputeBuffer(inputParams.Length, Marshal.SizeOf<InputParams>());
        terrainCompute.SetBuffer(noiseKernel, "inputParams", inputParamsBuffer);
        terrainCompute.SetBuffer(marchCubesKernel, "inputParams", inputParamsBuffer);

        outputDataBuffer = new ComputeBuffer(27, Marshal.SizeOf<OutputData>());
        terrainCompute.SetBuffer(noiseKernel, "outputData", outputDataBuffer);
        terrainCompute.SetBuffer(marchCubesKernel, "outputData", outputDataBuffer);

        densitiesBuffer = new ComputeBuffer(185193, sizeof(float));
        terrainCompute.SetBuffer(noiseKernel, "densities", densitiesBuffer);
        terrainCompute.SetBuffer(marchCubesKernel, "densities", densitiesBuffer);

        voxelIdsBuffer = new ComputeBuffer(110592, sizeof(int));
        terrainCompute.SetBuffer(noiseKernel, "voxelIds", voxelIdsBuffer);
        terrainCompute.SetBuffer(marchCubesKernel, "voxelIds", voxelIdsBuffer);

        verticesBuffer = new ComputeBuffer(2361960, Marshal.SizeOf<Vertex>());
        terrainCompute.SetBuffer(marchCubesKernel, "vertices", verticesBuffer);
        verticesBuffer.SetData(vertices);

        return;
    }
    private Dictionary<Vector3Int, List<PlantsManager.Plant>> plantListsByChunk = new();
    public class Cluster
    {
        public enum Status { disposed, loading, loaded, rendered };
        public Status status;
        public Vector3Int coord;
        public int lod;
        public bool isRenderer;
        public bool isRendererEnabled;
        public bool isCollider;
        public bool isColliderEnabled;
        public bool isPlantsLoading;
        public float[] densities = new float[185193];
        public int[] voxelIds = new int[110592];
        public Dictionary<Vector3Int, List<PlantsManager.Plant>> plants = new();
        public Chunk[] chunks = new Chunk[27];
        private ChunkSystem chunkSystem;
        public Cluster(out Cluster cluster)
        {
            cluster = this;
        }
        public bool Init(Vector3Int coord, int lod, ChunkSystem chunkSystem)
        {
            this.coord = coord;
            this.lod = lod;
            isRenderer = false;
            isCollider = false;
            isRendererEnabled = false;
            isColliderEnabled = false;
            isPlantsLoading = false;
            ChunkProperties.Instance.initializedVoxelIds.CopyTo(voxelIds, 0);
            this.chunkSystem = chunkSystem;
            Vector3Int centerCoord = coord * 3;
            int idx = 0;
            for (int x = -1; x < 2; x++)
                for (int y = -1; y < 2; y++)
                    for (int z = -1; z < 2; z++)
                    {
                        if (!chunkSystem.isRunning)
                        {
                            for (int j = 0; j < idx; j++)
                                chunks[j].DisposeAll();
                            return false;
                        }
                        Vector3Int eachCoord = centerCoord + new Vector3Int(x, y, z);
                        chunks[idx] = chunkSystem.InitChunk((eachCoord, lod));
                        idx++;
                    }
            status = Status.loading;
            return true;
        }
        public InputParams[] GetParams()
        {
            InputParams[] result = new InputParams[27];
            for (int i = 0; i < 27; i++)
                result[i] = chunks[i].GetParams();
            return result;
        }
        public void GetData(AsyncGPUReadbackRequest densitiesReq, AsyncGPUReadbackRequest voxelIdsReq)
        {
            densitiesReq.GetData<float>().CopyTo(densities);
            voxelIdsReq.GetData<int>().CopyTo(voxelIds);
        }
        public void DisposeRenderers(bool noFade = false)
        {
            if (isCollider)
            {
                foreach (Chunk chunk in chunks)
                    chunk.DisposeRenderer(true);
                isRenderer = false;
                isRendererEnabled= false;
            }
            else if (status != Status.disposed)
            {
                status = Status.disposed;
                foreach (Chunk chunk in chunks)
                {
                    chunk.DisposeRenderer(false, noFade);
                }
            }
        }
        public void DisposeColliders()
        {
            print(coord);
            if (isRenderer)
            {
                foreach (Chunk chunk in chunks)
                    chunk.DisposeCollider(true);
                isCollider = false;
                isColliderEnabled = false;
            }
            else if (status != Status.disposed)
            {
                status = Status.disposed;
                foreach (Chunk chunk in chunks)
                {
                    chunk.DisposeCollider(false);
                }
            }
            else return;
            if (lod == 0 && chunkSystem.CelestialBody.PlantsDensity != 0)
            {
                PlantsManager plantsManager = PlantsManager.Instance;
                foreach (Chunk chunk in chunks)
                    if (chunkSystem.plantListsByChunk.TryGetValue(chunk.coord, out var list))
                        foreach (var plant in list)
                        {
                            if (plant.bufferIdx == -1)
                            {
                                plantsManager.DisposeObject(plant);
                                plantsManager.RegistMesh(plant, chunkSystem.transform.position);
                            }
                        }
            }
        }
        public void DisposeCluster()
        {
            status = Status.disposed;
            PlantsManager plantsManager = PlantsManager.Instance;
            foreach (var eachLOD0Chunk in plants)
            {
                chunkSystem.plantListsByChunk.Remove(eachLOD0Chunk.Key);
                foreach (var plant in eachLOD0Chunk.Value)
                {
                    if (plant.bufferIdx == -1)
                        plantsManager.DisposeObject(plant, true);
                    else
                        plantsManager.DisposeMesh(plant, true);
                }
            }
            plants.Clear();
            if (isPlantsLoading) chunkSystem.PlantsLoadingQueue.Remove(this);
            GameManager.Instance.ClustersPool.Enqueue(this);
        }
        public void Generate(AsyncGPUReadbackRequest[] verticesReq)
        {
            for (int i = 0; i < 27; i++)
            {
                if (!chunks[i].isEmpty)
                {
                    chunks[i].Generate(verticesReq, i);
                }
            }
        }
        public void ActivateRenderers()
        {
            status = Status.rendered;
            isRenderer = true;
            isRendererEnabled = true;
            foreach (Chunk chunk in chunks)
            {
                chunk.ActivateRenderer();
                if (lod == chunkSystem.subCollLOD)
                    chunk.ActivateCollider();
            }
        }
        public void ActivateColliders()
        {
            status = Status.rendered;
            isCollider = true;
            isColliderEnabled = true;
            if (lod != 0)
                foreach (Chunk chunk in chunks)
                    chunk.ActivateCollider();
            else
            {
                PlantsManager plantsManager = PlantsManager.Instance;
                foreach (Chunk chunk in chunks)
                {
                    chunk.ActivateCollider();
                    if (chunkSystem.CelestialBody.PlantsDensity != 0 && chunk.chunkRenderer != null 
                        && chunkSystem.plantListsByChunk.TryGetValue(chunk.coord, out var list))
                        foreach (var plant in list)
                        {
                            if (plant.bufferIdx != -1)
                            {
                                plantsManager.DisposeMesh(plant);
                                plantsManager.RegistObject(plant);
                            }
                        }
                }
            }
        }
    }

    public class Chunk
    {
        public enum Status { Activated, Disabled, NoiseJob, Init };
        public Status status;
        private bool addBorder;
        public Vector3Int coord;
        public int lod;
        public float emissionValue;
        private Vector3 chunkPos;
        public bool isEmpty;
        public int scale;
        public ChunkSystem chunkSystem;
        private ChunkProperties chunkProperties;
        public Chunk()
        {
            chunkProperties = ChunkProperties.Instance;
            chunkProperties.AddActivedChunkCounter();
        }
        public void Init(bool addBorder, Vector3Int coord, int lod, int scale, ChunkSystem chunkSystem)
        {
            this.addBorder = addBorder;
            this.coord = coord;
            this.lod = lod;
            this.scale = scale;
            this.chunkSystem = chunkSystem;
            emissionValue = chunkSystem.CelestialBody.EmissionValue;
            chunkPos = coord * 16 * scale - Vector3.one * 16 * scale / 2;
            status = Status.Init;
        }
        Vector3 center = Vector3.zero; // 행성 중심 위치
        public void LoadData()
        {
            // 저장 데이터 읽기 추가 예정
        }
        public InputParams GetParams()
        {
            return new InputParams(scale, new float4(chunkPos.x, chunkPos.y, chunkPos.z, 0), addBorder ? 1 : 0);
        }
        public ChunkRenderer chunkRenderer;
        // 메시 정보
        public int vertexLength;
        public bool Generate(AsyncGPUReadbackRequest[] verticesReq, int chunkIdx)
        {
            status = Status.Disabled;
            if (isEmpty) return true;
            if (!chunkProperties.chunckRenderersPool.TryDequeue(out chunkRenderer))
            {
                chunkRenderer = Instantiate(chunkProperties.chunkRendererPrefab, chunkSystem.Transform).GetComponent<ChunkRenderer>();
                chunkRenderer.mesh = new Mesh();
                chunkRenderer.GameObject.SetActive(false);
            }
            if (lod != chunkSystem.MaxLOD)
                chunkRenderer.Transform.parent = chunkSystem.Transform;
            else
                chunkRenderer.Transform.parent = chunkSystem.maxLodChunks;
            chunkRenderer.Transform.localEulerAngles = Vector3.zero;
            chunkRenderer.Transform.localPosition = chunkPos;
            if (lod != 0)
            {
                chunkRenderer.Transform.localScale = new Vector3(0.999f, 0.999f, 0.999f);
                if (lod == chunkSystem.MaxLOD)
                    chunkRenderer.gameObject.layer = LayerMask.NameToLayer("MaxLOD");
                else
                    chunkRenderer.gameObject.layer = LayerMask.NameToLayer("Chunk");
            }
            else
            {
                chunkRenderer.Transform.localScale = Vector3.one;
                chunkRenderer.gameObject.layer = LayerMask.NameToLayer("LOD0");
            }
            // 메시 생성
            chunkRenderer.SetMesh(verticesReq, chunkSystem.outputData, chunkIdx, chunkSystem.CelestialBody.EmissionValue, this);

            status = Status.Disabled;
            return false;
        }
        public void ActivateRenderer()
        {
            if (chunkRenderer != null)
            {
                chunkRenderer.GameObject.SetActive(true);
                chunkRenderer.Fade(true);
                status = Status.Activated;
            }
        }
        public void ActivateCollider()
        {
            if (chunkRenderer != null)
            {
                chunkRenderer.GameObject.SetActive(true);
                chunkRenderer.SetCollider(true);
            }
        }
        public void DisableRnederer()
        {
            if (chunkRenderer != null)
            {
                chunkRenderer.Fade(false);
                status = Status.Disabled;
            }
        }
        public void DisposeRenderer(bool isCollider = false, bool noFade = false)
        {
            if (chunkRenderer != null)
            {
                if (isCollider)
                    chunkRenderer.Fade(false);
                else
                {
                    chunkRenderer.SetCollider(false);
                    if (noFade) chunkRenderer.Dispose(null, true);
                    else chunkRenderer.Fade(false, true);
                    chunkRenderer = null;
                }
            }
            if (!isCollider) GameManager.Instance.ChunksPool.Enqueue(this);
        }
        public void DisposeCollider(bool isRenderer = false)
        {
            if (chunkRenderer != null)
            {
                chunkRenderer.SetCollider(false);
                if (!isRenderer)
                {
                    chunkRenderer.Dispose();
                    chunkRenderer = null;
                }
            }
            if (!isRenderer) GameManager.Instance.ChunksPool.Enqueue(this);
        }
        public void GeneratePlants(Dictionary<Vector3Int, List<PlantsManager.Plant>> plants)
        {
            if (chunkRenderer != null)
            {
                int seed = (int)math.hash(new int4(coord.x, coord.y, coord.z, chunkSystem.CelestialBody.PlantsSeed));
                System.Random rng = new System.Random(seed);
                // 천체 중심에서 청크를 담을 수 있는 원뿔의 방향과 각도 구하기
                int chunkWidth = chunkSystem.scalesByLod[chunkSystem.plantsLOD] * 16;
                int chunkWidthHalf = chunkWidth / 2;
                Vector3 chunkPos = chunkRenderer.transform.position;
                Vector3 chunkCenter = chunkPos + new Vector3(chunkWidthHalf, chunkWidthHalf, chunkWidthHalf);
                Vector3 centerDir = (chunkCenter - chunkSystem.transform.position).normalized;
                // cone의 중심이 천체 중심일 때 천체 반지름이 길어질수록 Dir의 정밀도가 부족해짐 => cone의 꼭짓점을 지표면으로 당기고 길이 고정
                float dis = 1000;
                Vector3 coneCenter = chunkCenter - centerDir * dis;
                float maxAngle = 0;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 cornerPos = chunkPos + new Vector3((i & 1) == 1 ? chunkWidth : 0, (i & 2) == 2 ? chunkWidth : 0, (i & 4) == 4 ? chunkWidth : 0);
                    Vector3 cornerDir = (cornerPos - coneCenter).normalized;
                    float angle = Vector3.Angle(cornerDir, centerDir);
                    maxAngle = Mathf.Max(maxAngle, angle);
                }
                // 면적 비례 랜덤 나무 수 계산
                float radius = Mathf.Sin(maxAngle * Mathf.Deg2Rad) * dis;
                double area = Mathf.PI * radius * radius;
                double meanTreeCount = area * chunkSystem.CelestialBody.PlantsDensity;
                int treeCount = Utils.Poisson(meanTreeCount, rng);
                // 나무 랜덤 위치 선정 && 청크 범위 내 메쉬인지 검사
                RaycastHit[] rayBuffer = ChunkProperties.Instance.RayBuffer;
                PlantsManager plantsManager = PlantsManager.Instance;
                for (int i = 0; i < treeCount; i++)
                {
                    Vector3 randDir = Utils.RandomDirectionInCone(centerDir, maxAngle, rng);
                    Vector3 rayStartPos = coneCenter + randDir * (dis + 1000);
                    int plantId = rng.Next(0, 3);
                    int hitCount = Physics.RaycastNonAlloc(rayStartPos, -randDir, rayBuffer, 2000, 1 << LayerMask.NameToLayer("Chunk"));
                    if (hitCount != 0)
                    {
                        for (int j = 0; j < hitCount; j++)
                        {
                            Vector3 coordInChunk = rayBuffer[j].point - chunkPos;
                            if (coordInChunk.x >= 0 && coordInChunk.x <= chunkWidth && coordInChunk.y >= 0 && coordInChunk.y <= chunkWidth && coordInChunk.z >= 0 && coordInChunk.z <= chunkWidth)
                            {
                                Vector3Int lod0Coord = chunkSystem.GetChunkCoord(rayBuffer[j].point - chunkSystem.transform.position);
                                List<PlantsManager.Plant> list;
                                if (!plants.TryGetValue(lod0Coord, out list))
                                {
                                    list = new();
                                    plants[lod0Coord] = list;
                                    chunkSystem.plantListsByChunk[lod0Coord] = list;
                                }
                                PlantsManager.Plant plant = null;
                                if (!plantsManager.PlantsPool.TryDequeue(out plant)) plant = new();
                                PlantType plantType = plantsManager.plantTypes[plantId];
                                Quaternion plantRot = Quaternion.Euler(plantType.rotation);
                                plant.plantId = plantId;
                                plant.pos = rayBuffer[j].point - chunkSystem.transform.position;
                                plant.quaternion = Quaternion.LookRotation(-plant.pos) * Quaternion.Euler(new Vector3(-90, 0, 0)) * plantRot;
                                plant.scale = plantType.scale;
                                list.Add(plant);
                                if (chunkSystem.loadedClusters[0].TryGetValue(chunkSystem.GetChunkCoord(lod0Coord, 3), out Cluster cluster) && cluster.isColliderEnabled)
                                    plantsManager.RegistObject(plant);
                                else
                                    plantsManager.RegistMesh(plant, chunkSystem.transform.position);
                                break;
                            }
                        }
                    }
                }
            }
        }
        #region 사용되지 않음
        // 마칭 큐브 잡
        [BurstCompile]
        private struct MarchCubesJob : IJobParallelFor
        {
            [ReadOnly] public int scale;
            [ReadOnly] public NativeArray<float> densities;
            [ReadOnly] public NativeArray<int> voxelTypes;
            [ReadOnly] public bool addBorder;

            [ReadOnly] public NativeArray<Vector3Int> Corners;
            [ReadOnly] public NativeHashMap<Vector3Int, int> CornerIndexMap;
            [ReadOnly] public NativeArray<Vector3> Edges;
            [ReadOnly] public NativeArray<int> Triangles;
            [ReadOnly] public NativeArray<VoxelType> NativeVoxelType;

            public NativeQueue<PolygonData>.ParallelWriter data;

            public void Execute(int index)
            {
                int xlen = addBorder ? 18 : 16;
                int ylen = addBorder ? 18 : 16;
                Vector3Int coord = new Vector3Int(index % xlen,
                                                  index / xlen % ylen,
                                                  index / (xlen * ylen));
                NativeArray<float> cubeCorners = new NativeArray<float>(8, Allocator.Temp);
                for (int i = 0; i < 8; i++)
                {
                    Vector3Int corner = coord + Corners[i];
                    cubeCorners[i] = densities[corner.x + corner.y * (xlen + 1) + corner.z * (xlen + 1) * (ylen + 1)];
                }

                int configIndex = GetConfigIndex(cubeCorners);
                if (configIndex == 0 || configIndex == 255)
                {
                    cubeCorners.Dispose();
                    return;
                }
                if (addBorder)
                {
                    coord.x--;
                    coord.y--;
                    coord.z--;
                }
                int voxelTypesIdx = Mathf.Clamp(coord.x, 0, 15) + Mathf.Clamp(coord.y, 0, 15) * 16 + Mathf.Clamp(coord.z, 0, 15) * 256;
                int edgeIndex = 0;
                PolygonData tempData = new PolygonData();
                for (int t = 0; t < 5; t++)
                {
                    for (int v = 0; v < 3; v++)
                    {
                        int triTableValue = Triangles[configIndex * 16 + edgeIndex];

                        if (triTableValue == -1)
                            return;
                        
                        Vector3 edgeStart = coord + Edges[triTableValue * 2];
                        Vector3 edgeEnd = coord + Edges[triTableValue * 2 + 1];

                        Vector3 vertex = Vector3.Lerp(edgeStart, edgeEnd, (0.5f - cubeCorners[CornerIndexMap[ToVector3Int(Edges[triTableValue * 2])]]) /
                            (cubeCorners[CornerIndexMap[ToVector3Int(Edges[triTableValue * 2 + 1])]] - cubeCorners[CornerIndexMap[ToVector3Int(Edges[triTableValue * 2])]]));
                        // 병렬 잡이므로 버텍스 3개씩 묶어 Enqueue
                        if (v == 0)
                        {
                            tempData.vertex1 = vertex * scale;
                            tempData.color1 = NativeVoxelType[voxelTypes[voxelTypesIdx]].color;
                            tempData.uv1 = new Vector2(NativeVoxelType[voxelTypes[voxelTypesIdx]].metallic, NativeVoxelType[voxelTypes[voxelTypesIdx]].smoothness);
                        }
                        else if (v== 1)
                        {
                            tempData.vertex2 = vertex * scale;
                            tempData.color2 = NativeVoxelType[voxelTypes[voxelTypesIdx]].color;
                            tempData.uv2 = new Vector2(NativeVoxelType[voxelTypes[voxelTypesIdx]].metallic, NativeVoxelType[voxelTypes[voxelTypesIdx]].smoothness);
                        }
                        else
                        {
                            tempData.vertex3 = vertex * scale;
                            tempData.color3 = NativeVoxelType[voxelTypes[voxelTypesIdx]].color;
                            tempData.uv3 = new Vector2(NativeVoxelType[voxelTypes[voxelTypesIdx]].metallic, NativeVoxelType[voxelTypes[voxelTypesIdx]].smoothness);
                        }

                        edgeIndex++;
                    }
                    data.Enqueue(tempData);
                }
                cubeCorners.Dispose();
            }
            private int GetConfigIndex(NativeArray<float> cubeCorners)
            {
                int configIndex = 0;

                for (int i = 0; i < 8; i++)
                {
                    if (cubeCorners[i] > 0.5)
                    {
                        configIndex |= 1 << i;
                    }
                }

                return configIndex;
            }
            private Vector3Int ToVector3Int(Vector3 vector)
            {
                return new Vector3Int((int)vector.x, (int)vector.y, (int)vector.z);
            }
        }
        // 마칭큐브 결과 정리 잡
        [BurstCompile]
        private struct OrganizeJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<PolygonData> polygonsData;
            public NativeArray<VertexJ> verticesData;
            public NativeArray<int> indicesData;
            public void Execute(int index)
            {
                int polygonIndex = index / 3;
                int vertexNum = index % 3;
                if (vertexNum == 0)
                {
                    verticesData[index] = new VertexJ()
                    {
                        position = polygonsData[polygonIndex].vertex1,
                        color = polygonsData[polygonIndex].color1,
                        uv2 = polygonsData[polygonIndex].uv1
                    };
                }
                else if (vertexNum == 1)
                {
                    verticesData[index] = new VertexJ()
                    {
                        position = polygonsData[polygonIndex].vertex2,
                        color = polygonsData[polygonIndex].color2,
                        uv2 = polygonsData[polygonIndex].uv2
                    };
                }
                else
                {
                    verticesData[index] = new VertexJ()
                    {
                        position = polygonsData[polygonIndex].vertex3,
                        color = polygonsData[polygonIndex].color3,
                        uv2 = polygonsData[polygonIndex].uv3
                    };
                }
                indicesData[index] = index;
            }
        }
        // 지형 생성 노이즈 잡
        [BurstCompile]
        private struct LibNoiseJob : IJobParallelFor
        {
            [ReadOnly] public int celestialBodyId;
            [ReadOnly] public NativeArray<ModuleData> noiseModule;
            [ReadOnly] public NativeArray<float> strengths;
            [ReadOnly] public int scale;
            [ReadOnly] public Vector3 chunkPos;
            [ReadOnly] public bool addBorder;
            [ReadOnly] public float planetDiameter;
            [ReadOnly] public int densitiesLength;
            public NativeArray<float> densities;
            [NativeDisableParallelForRestriction] public NativeArray<int> voxelTypes;
            public void Execute(int index)
            {
                int xlen = addBorder ? 19 : 17;
                int ylen = addBorder ? 19 : 17;
                Vector3Int coord = new Vector3Int(index % xlen + (addBorder ? -1 : 0), 
                                                  index / xlen % ylen + (addBorder ? -1 : 0),
                                                  index / (xlen * ylen) + (addBorder ? -1 : 0));
                Vector3 pos = coord * scale + chunkPos;

                float distance = Vector3.Distance(Vector3.zero, pos);

                if (celestialBodyId == 0)
                {
                    // Density
                    float value = Perlin.GetBurstValue(pos.x, pos.y, pos.z, noiseModule, 0) * strengths[0];
                    float currentDensity = (distance + value) / planetDiameter;
                    densities[index] = currentDensity;
                    // VoxelType
                    if (coord.x >= 0 && coord.x < 16 && coord.y >= 0 && coord.y < 16 && coord.z >= 0 && coord.z < 16)
                    {
                        int index16 = coord.x + coord.y * 16 + coord.z * 256;
                        if (voxelTypes[index16] != -1) return;
                        pos = coord * scale + chunkPos;
                        value = Perlin.GetBurstValue(pos.x, pos.y, pos.z, noiseModule, 1);
                        if (value > 0f)
                            voxelTypes[index16] = 1;
                        else
                            voxelTypes[index16] = 0;
                    }
                }
                else if (celestialBodyId == 1)
                {
                    // Density
                    float value = Perlin.GetBurstValue(pos.x, pos.y, pos.z, noiseModule, 0) * strengths[0];
                    float currentDensity = (distance + value) / planetDiameter;
                    densities[index] = currentDensity;
                    // VoxelType
                    if (coord.x >= 0 && coord.x < 16 && coord.y >= 0 && coord.y < 16 && coord.z >= 0 && coord.z < 16)
                    {
                        int index16 = coord.x + coord.y * 16 + coord.z * 256;
                        if (voxelTypes[index16] != -1) return;
                        pos = coord * scale + chunkPos;
                        value = Perlin.GetBurstValue(pos.x, pos.y, pos.z, noiseModule, 1);
                        if (value > 0f)
                            voxelTypes[index16] = 1;
                        else
                            voxelTypes[index16] = 0;
                    }
                }
                else if (celestialBodyId == 2)
                {
                    // Density
                    float value = Perlin.GetBurstValue(pos.x, pos.y, pos.z, noiseModule, 0) * strengths[0];
                    float currentDensity = (distance + value) / planetDiameter;
                    densities[index] = currentDensity;
                    // VoxelType
                    if (coord.x >= 0 && coord.x < 16 && coord.y >= 0 && coord.y < 16 && coord.z >= 0 && coord.z < 16)
                    {
                        int index16 = coord.x + coord.y * 16 + coord.z * 256;
                        if (voxelTypes[index16] != -1) return;
                        pos = coord * scale + chunkPos;
                        value = Perlin.GetBurstValue(pos.x, pos.y, pos.z, noiseModule, 1);
                        if (value > 0f)
                            voxelTypes[index16] = 3;
                        else
                            voxelTypes[index16] = 2;
                    }
                }
                else if (celestialBodyId == 3)
                {
                    // Density
                    float value = Perlin.GetBurstValue(pos.x, pos.y, pos.z, noiseModule, 0) * strengths[0];
                    float currentDensity = (distance + value) / planetDiameter;
                    densities[index] = currentDensity;
                    // VoxelType
                    if (coord.x >= 0 && coord.x < 16 && coord.y >= 0 && coord.y < 16 && coord.z >= 0 && coord.z < 16)
                    {
                        int index16 = coord.x + coord.y * 16 + coord.z * 256;
                        if (voxelTypes[index16] != -1) return;
                        pos = coord * scale + chunkPos;
                        value = Perlin.GetBurstValue(pos.x, pos.y, pos.z, noiseModule, 1);
                        if (value > 0f)
                            voxelTypes[index16] = 1;
                        else
                            voxelTypes[index16] = 0;
                    }
                }
                else if (celestialBodyId == 4)
                {
                    // Density
                    float value = Perlin.GetBurstValue(pos.x, pos.y, pos.z, noiseModule, 0) * strengths[0];
                    float currentDensity = (distance + value) / planetDiameter;
                    densities[index] = currentDensity;
                    // VoxelType
                    if (coord.x >= 0 && coord.x < 16 && coord.y >= 0 && coord.y < 16 && coord.z >= 0 && coord.z < 16)
                    {
                        int index16 = coord.x + coord.y * 16 + coord.z * 256;
                        if (voxelTypes[index16] != -1) return;
                        pos = coord * scale + chunkPos;
                        value = Perlin.GetBurstValue(pos.x, pos.y, pos.z, noiseModule, 1);
                        if (value > 0f)
                            voxelTypes[index16] = 5;
                        else
                            voxelTypes[index16] = 4;
                    }
                }
            }
        }
        #endregion
        public void DisposeAll()
        {
            
        }
    }
    private void OnDestroy()
    {
        isRunning = false;
        for (int i = 0; i < loadedClusters.Count(); i++)
        {
            foreach (Cluster cluster in loadedClusters[i].Values)
            {
                foreach(Chunk chunk in cluster.chunks)
                    chunk.DisposeAll();
            }
        }
        while (gameManager.ChunksPool.TryDequeue(out Chunk result))
        {
            result.DisposeAll();
        }
        cornersBuffer.Release();
        cornerIndexMapBuffer.Release();
        edgesBuffer.Release();
        trianglesBuffer.Release();
        voxelTypesBuffer.Release();
        noiseParamsBuffer.Release();
        inputParamsBuffer.Release();
        outputDataBuffer.Release();
        densitiesBuffer.Release();
        voxelIdsBuffer.Release();
        verticesBuffer.Release();
    }
}