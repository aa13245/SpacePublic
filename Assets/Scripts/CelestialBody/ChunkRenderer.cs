using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

public class ChunkRenderer : MonoBehaviour
{
    public MeshFilter meshFilter;
    public MeshRenderer meshRenderer;
    public Mesh mesh;
    public MeshCollider coll;
    public Transform Transform;
    public GameObject GameObject;
    private MaterialPropertyBlock materialPropertyBlock;

    public ChunkSystem.Chunk chunk;
    private void Awake()
    {
        materialPropertyBlock = new MaterialPropertyBlock();
        meshRenderer.GetPropertyBlock(materialPropertyBlock);
    }
    public void SetMesh(AsyncGPUReadbackRequest[] verticesReq, ChunkSystem.OutputData[] outputData, int idx, float emissionValue, ChunkSystem.Chunk chunk)
    {
        int length = outputData[idx].vertexCounter;
        if (length == 0) return;
        // 버텍스 포맷 정의
        mesh.SetVertexBufferParams(length, ChunkProperties.Instance.vertexAttributeDescriptors);
        // 버퍼에 직접 데이터 넣기
        mesh.SetVertexBufferData(verticesReq[idx].GetData<Vertex>(), 0, 0, length);

        // 인덱스 설정
        mesh.SetIndexBufferParams(length, IndexFormat.UInt32);
        mesh.SetIndexBufferData(ChunkProperties.Instance.Indices, 0, 0, length);
        // 서브메쉬 설정
        mesh.SetSubMesh(0, new SubMeshDescriptor(0, length));

        mesh.Optimize();
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        mesh.UploadMeshData(false);

        meshFilter.sharedMesh = mesh;
        coll.sharedMesh = mesh;
        
        fadeValue = 0;
        materialPropertyBlock.SetFloat("_EmissionValue", emissionValue);
        materialPropertyBlock.SetFloat("_Scale", chunk.scale);
        meshRenderer.SetPropertyBlock(materialPropertyBlock);

        this.chunk = chunk;
    }
    private void SetMeshRenderer(bool enable)
    {
        if (chunk.lod != chunk.chunkSystem.MaxLOD)
        {
            meshRenderer.enabled = enable;
        }
        else
        {
            if (enable)
            {
                meshRenderer.enabled = true;
                GameObject.layer = LayerMask.NameToLayer("MaxLOD");
            }
            else
                GameObject.layer = LayerMask.NameToLayer("Map");
        }
    }
    public void SetCollider(bool enable)
    {
        try
        {
            coll.enabled = enable;
        }
        catch
        {

        }
    }
    public void ClearMesh()
    {
        mesh.Clear();
    }

    // Dither Fade
    private float fadeTime = 1;
    private float fadeValue = 0;
    private Coroutine fadeCoroutine = null;
    private bool outOrIn;
    public void Fade(bool outOrIn, bool dispose = false)
    {
        if (fadeCoroutine != null && outOrIn)
            StopCoroutine(fadeCoroutine);
        fadeCoroutine = StartCoroutine(FadeCoroutine(outOrIn, dispose));
        this.outOrIn = outOrIn;
    }
    private IEnumerator FadeCoroutine(bool outOrIn, bool dispose)
    {
        Coroutine self = fadeCoroutine;
        // In
        if (outOrIn)
        {
            SetMeshRenderer(true);
            while (fadeValue < 1)
            {
                fadeValue = Mathf.Min(fadeValue + Time.unscaledDeltaTime / fadeTime, 1);
                materialPropertyBlock.SetFloat("_Dither", fadeValue);
                meshRenderer.SetPropertyBlock(materialPropertyBlock);
                yield return null;
            }
        }
        // Out
        else
        {
            yield return new WaitForSecondsRealtime(fadeTime);
            yield return null;
            float value = fadeValue;
            while (value > 0)
            {
                float delta = Time.unscaledDeltaTime / fadeTime;
                value -= delta;
                fadeValue = Mathf.Max(fadeValue - delta, 0);
                materialPropertyBlock.SetFloat("_Dither", fadeValue);
                meshRenderer.SetPropertyBlock(materialPropertyBlock);
                yield return null;
            }
            SetMeshRenderer(false);
        }
        if (fadeCoroutine == self) fadeCoroutine = null;
        if (dispose)
            Dispose(self);
    }
    public void Dispose(Coroutine self = null, bool force = false)
    {
        if (force)
        {
            if (fadeCoroutine != null)
            {
                StopCoroutine(fadeCoroutine);
                fadeCoroutine = null;
            }
            GameObject.SetActive(false);
            Transform.parent = GameManager.Instance.poolObjects;
            ChunkProperties.Instance.chunckRenderersPool.Enqueue(this);
        }
        else if (fadeCoroutine == null || fadeCoroutine != self)
        {
            GameObject.SetActive(false);
            Transform.parent = GameManager.Instance.poolObjects;
            ChunkProperties.Instance.chunckRenderersPool.Enqueue(this);
        }
    }
}