using System.Collections.Generic;
using UnityEngine;

public class EntityObject : MonoBehaviour
{
    public Rigidbody rb;
    public Collider coll;

    public HashSet<Vector3Int> LoadedClusters { get; set; } = new();
    public HashSet<Vector3Int> TargetClusterCoords {  get; set; } = new();

    public void ClearChunkLoad()
    {
        LoadedClusters.Clear();
        TargetClusterCoords.Clear();
    }
}
