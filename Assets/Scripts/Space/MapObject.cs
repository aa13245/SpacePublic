using UnityEngine;

public class MapObject : MonoBehaviour
{
    public enum ObjectKind { Object, CelestialBody }
    public ObjectKind Kind { get; set; }
    public GameManager.EntityProperty EntityProperty { get; set; }
    public CelestialBody CelestialBody { get; set; }
}
