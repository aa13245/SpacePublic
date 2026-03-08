using UnityEngine;
using UnityEngine.Splines;

public class CelestialBody : MonoBehaviour
{
    [field: SerializeField] public int Id { get; private set; }
    [field: SerializeField] public string Name { get; private set; }
    [field: SerializeField] public float Radius { get; private set; }
    [field: SerializeField] public float MantleRadius { get; private set; }
    [field: SerializeField] public float AtmosphereAltitude { get; private set; }
    [field: SerializeField] public float EmissionValue { get; private set; }
    [field: SerializeField] public float RotationPeriod { get; private set; } // 자전 주기
    [field: SerializeField] public float RotationCurrentTime { get; set; } = 0; // 자전 현재 시간
    [field: SerializeField] public double OrbitalRadius { get; private set; } // 궤도 반지름
    [field: SerializeField] public float OrbitalPeriod { get; private set; } // 공전 주기
    [field: SerializeField] public float OrbitalCurrentTime { get; set; } = 0; // 공전 현재 시간
    [field: SerializeField] public Vector3 OrbitalRot { get; private set; } // 공전축 각도
    public Quaternion OrbitalQuat { get; private set; }
    public Vector3 Omega { get; private set; } // 각속도 벡터
    [field: SerializeField] public double Mass { get; private set; }
    public Vector3d Position { get; set; }
    public Vector3 Rotaion { get; set; }
    public Quaternion RotVelocity { get; private set; } // Rad
    public Vector3d VectorFromPlayer { get; set; }
    public Vector3d DirFromPlayer { get; set; }
    public double DisFromPlayer { get; set; }
    public double Speed { get; private set; }
    public Vector3d Velocity { get; set; }
    [field: SerializeField] public double InnerReferenceRange { get; private set; }
    [field: SerializeField] public double OuterReferenceRange { get; private set; }
    [field: SerializeField] public double InnerSOIRange { get; private set; }
    [field: SerializeField] public double OuterSOIRange { get; private set; }
    public double OuterSOIRangeSqr { get; private set; }
    [field: SerializeField] public float PlantsDensity { get; private set; }
    [field: SerializeField] public int PlantsSeed { get; private set; }
    [field:SerializeField] public Color LeafColor { get; private set; }
    [field: SerializeField] public Color WoodColor { get; private set; }
    [field: SerializeField] public NoiseParams[] NoiseParams { get; private set; }
    [field: SerializeField] public MapObject MapObject { get; private set; }
    public ChunkSystem ChunkSystem { get; private set; }
    public Atmosphere Atmosphere { get; private set; }
    public SplineExtrude OrbitLine { get; private set; }
    public void Init()
    {
        ChunkSystem = GetComponent<ChunkSystem>();
        Atmosphere = GetComponentInChildren<Atmosphere>();
        OrbitLine = Instantiate(WorldMap.Instance.LineRendererPrefab, GameManager.Instance.MapObjects).GetComponent<SplineExtrude>();
        MapObject.Kind = MapObject.ObjectKind.CelestialBody;
        MapObject.CelestialBody = this;
        OuterSOIRangeSqr = OuterSOIRange * OuterSOIRange;
        OrbitalPeriod = GameManager.Instance.RevolvePeriod(OrbitalRadius, CelestialBodiesManager.Instance.Planet.Mass);
        ChunkSystem.mantle.localScale = new Vector3(MantleRadius * 2, MantleRadius * 2, MantleRadius * 2);
        // 좌표 초기화
        float angle = 2 * Mathf.PI / OrbitalPeriod * OrbitalCurrentTime;
        double x = OrbitalRadius * Mathf.Cos(angle);
        double z = OrbitalRadius * Mathf.Sin(angle);
        OrbitalQuat = Quaternion.Euler(OrbitalRot);
        Position = OrbitalQuat * new Vector3d(x, 0, z);
        // 속력 초기화
        Speed = OrbitalRadius * 2 * Mathf.PI / OrbitalPeriod;
        // 속도 초기화
        Velocity = new Vector3d(-Mathf.Sin(angle) * Speed, 0f, Mathf.Cos(angle) * Speed);
        RotVelocity = Quaternion.AngleAxis(360 / RotationPeriod, -Vector3.up);
        // 각속도 크기 (rad/sec)
        float omegaMag = 2f * Mathf.PI / RotationPeriod;
        // 각속도 벡터
        Omega = -Vector3.up * omegaMag;
        // 서브 컴포넌트 초기화
        ChunkSystem.Init(this);
        if (Atmosphere != null) Atmosphere.Init(this);

        if (Id == 0)
        {
            Position = new Vector3d(0, 0, 0);
            Velocity = new Vector3d(0, 0, 0);
            Speed = 0;
        }
    }
}
