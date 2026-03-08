using System;
using System.Collections.Generic;
using UnityEngine;

public class PlantsManager : MonoBehaviour
{
    public static PlantsManager Instance { get; private set; }
    private void Awake()
    {
        Instance = this;
        plantsBuffersByType = new List<PlantsBufferByType>[plantTypes.Length];
        for (int i = 0; i < plantsBuffersByType.Length; i++)
            plantsBuffersByType[i] = new();
        for (int i = 0; i < 2000; i++)
            PlantsPool.Enqueue(new Plant());
        plantObjectPoolsByType = new Queue<GameObject>[plantTypes.Length];
        for (int i = 0; i < plantTypes.Length; i++)
        {
            plantObjectPoolsByType[i] = new();
        }
    }
    public PlantType[] plantTypes;
    [Serializable]
    public class Plant
    {
        public int plantId;
        public Vector3 pos;
        public Quaternion quaternion;
        public Vector3 scale;
        public int bufferIdx;
        public int index;
        public GameObject obj;
    }
    public Queue<Plant> PlantsPool { get; } = new();
    public Queue<GameObject>[] plantObjectPoolsByType;
    public class PlantsBufferByType
    {
        public Matrix4x4[] matrices;
        public Plant[] plants;
        public int counter;
        public PlantsBufferByType()
        {
            matrices = new Matrix4x4[1023]; plants = new Plant[1023]; counter = 0;
        }
    }
    private List<PlantsBufferByType>[] plantsBuffersByType;
    private List<Plant> plantObjects = new (500);
    public void RegistObject(Plant plant)
    {
        GameObject obj = null;
        if (!plantObjectPoolsByType[plant.plantId].TryDequeue(out obj))
            obj = Instantiate(plantTypes[plant.plantId].prefab);
        plant.obj = obj;
        obj.SetActive(true);
        obj.transform.parent = GameManager.Instance.ReferenceBody.transform;
        obj.transform.localPosition = plant.pos;
        obj.transform.rotation = plant.quaternion;
        obj.transform.localScale = plant.scale;
        plantObjects.Add(plant);
        plant.index = plantObjects.Count - 1;
        plant.bufferIdx = -1;
        print(1 +"/"+plant.index);
    }
    public void DisposeObject(Plant plant, bool disposePlant = false)
    {
        GameObject obj = plantObjects[plant.index].obj;
        obj.SetActive(false);
        obj.transform.parent = GameManager.Instance.poolObjects;
        plantObjectPoolsByType[plant.plantId].Enqueue(obj);
        if (plant.index != plantObjects.Count - 1)
        {
            plantObjects[plant.index] = plantObjects[plantObjects.Count - 1];
            plantObjects[plantObjects.Count - 1].index = plant.index;
        }
        plantObjects.RemoveAt(plantObjects.Count - 1);
        plant.bufferIdx = 0;
        if (disposePlant) PlantsPool.Enqueue(plant);
    }
    public void RegistMesh(Plant plant, Vector3 CelestialBodyCenter)
    {
        List<PlantsBufferByType> buffers = plantsBuffersByType[plant.plantId];
        PlantsBufferByType buffer = null;
        int bufferIdx = 0;
        // 빈 자리 찾기
        for (int i = 0; i < buffers.Count; i++)
        {
            if (buffers[i].counter < 1023)
            {
                buffer = buffers[i];
                bufferIdx = i;
                break;
            }
        }
        // 배열이 꽉 찼으면(1023개) 배열 추가 생성
        if (buffers.Count == 0 || buffers[buffers.Count - 1].counter == 1023)
        {
            buffer = new();
            buffers.Add(buffer);
            bufferIdx = buffers.Count - 1;
        }

        buffer.counter++;
        buffer.matrices[buffer.counter - 1] = Matrix4x4.TRS(plant.pos + CelestialBodyCenter, plant.quaternion, plant.scale);
        buffer.plants[buffer.counter - 1] = plant;
        plant.bufferIdx = bufferIdx;
        plant.index = buffer.counter - 1;
    }
    public void DisposeMesh(Plant plant, bool disposePlant = false)
    {
        List<PlantsBufferByType> buffers = plantsBuffersByType[plant.plantId];
        int lastBufferIdx = -1;
        int lastIdx = 0;
        for (int i = 0; i < buffers.Count; i++)
        {
            if (buffers[i].counter == 0)
                break;
            lastBufferIdx = i;
            lastIdx = buffers[i].counter - 1;
        }
        if (lastBufferIdx == -1) return;
        // 맨 뒤가 나일 때
        if (lastBufferIdx == plant.bufferIdx && lastIdx == plant.index)
        {
            buffers[lastBufferIdx].counter--;
        }
        // 맨 뒤 요소를 내 위치로 변경
        else
        {
            Plant lastPlant = buffers[lastBufferIdx].plants[lastIdx];
            buffers[plant.bufferIdx].matrices[plant.index] = buffers[lastBufferIdx].matrices[lastIdx];
            buffers[plant.bufferIdx].plants[plant.index] = lastPlant;
            buffers[lastBufferIdx].counter--;
            lastPlant.bufferIdx = plant.bufferIdx;
            lastPlant.index = plant.index;
        }
        if (disposePlant) PlantsPool.Enqueue(plant);
    }
    public void ShiftPos(Vector3 value)
    {
        for (int plantId = 0; plantId < plantTypes.Length; plantId++)
        {
            foreach (PlantsBufferByType buffer in plantsBuffersByType[plantId])
            {
                for (int i = 0; i < buffer.counter; i++)
                {
                    buffer.matrices[i].m03 += value.x;
                    buffer.matrices[i].m13 += value.y;
                    buffer.matrices[i].m23 += value.z;
                }
            }
        }
    }
    private void LateUpdate()
    {
        if (!WorldMap.Instance.WorldMapMode)
            for (int plantId = 0; plantId < plantTypes.Length; plantId++)
            {
                foreach (PlantsBufferByType buffer in plantsBuffersByType[plantId])
                {
                    if (buffer.counter <= 0) break;
                    PlantType plantType = plantTypes[plantId];
                    Graphics.DrawMeshInstanced(plantType.mesh, 0, plantType.material, buffer.matrices, buffer.counter, null, UnityEngine.Rendering.ShadowCastingMode.Off);
                }
            }
    }
}

