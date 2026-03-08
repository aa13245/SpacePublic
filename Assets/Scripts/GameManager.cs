using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using UnityEngine;
using static ChunkSystem;

public class GameManager : MonoBehaviour
{
    #region singleton
    public static GameManager Instance { get; private set; }
    private void Awake()
    {
        if (Instance == null)
            Instance = this;
        else
            Destroy(gameObject);
        Application.targetFrameRate = 240;
    }
    #endregion
    public CelestialBodiesManager celestialBodiesManager;

    public Transform entityObjects;
    public Transform mapObjects;
    public Transform poolObjects;
    public Transform EntityObjects { get => entityObjects; }
    public Transform MapObjects { get => mapObjects; }

    public GameObject mapObjectPrefab;
    public GameObject objectPrefab;
    public GameObject testPlayer;
    private CelestialBody referenceBody;
    public CelestialBody ReferenceBody
    { 
        get { return referenceBody; }
        set
        {
            if (referenceBody != null)
            {
                referenceBody.ChunkSystem.UnloadExeptMaxLOD();
                referenceBody.ChunkSystem.isActivated = false;
                if (referenceBody.Atmosphere != null) referenceBody.Atmosphere.Exit();
            }
            Shader.SetGlobalFloat("_EmissionValue", value.EmissionValue);
            Shader.SetGlobalFloat("_PlanetRadius", value.Radius);
            Shader.SetGlobalFloat("_AtmosphereAltitude", value.AtmosphereAltitude);
            Shader.SetGlobalColor("_LeafColor", value.LeafColor);
            Shader.SetGlobalColor("_WoodColor", value.WoodColor);
            if (value.Id != 0)
                value.ChunkSystem.isActivated = true;
            referenceBody = value;
        }
    }

    public Vector3d FloatingOriginPos { get; private set; } // 참조 천체로부터의 FloatingOrigin의 좌표
    public Quaternion ReferenceRot { get; set; } // 참조 천체의 현재 회전값
    public Quaternion InversedReferenceRot { get; set; } // Inverse
    public class EntityProperty
    {
        public EntityObject EntityObject { get; set; }
        public MapIcon MapIcon { get; private set; }
        public string Name { get; set; }
        public float Mass { get; set; }
        public Vector3d Position { get; set; }
        public Vector3 Rotation { get; set; }
        public Vector3d Velocity { get; set; }
        public CelestialBody SOICelestialBody { get; set; }
        public double SOIAltitude { get; set; }
        public EntityProperty(string name, float mass, Vector3d pos, Vector3 rot, Vector3d velocity, CelestialBody refBody = null)
        {
            Name = name; Mass = mass; Position = pos; Rotation = rot; Velocity = velocity;
            MapIcon = Instantiate(Instance.mapObjectPrefab, Instance.MapObjects).GetComponent<MapIcon>();
            MapIcon.MapObject.EntityProperty = this;
            SOICelestialBody = refBody;
        }
    }
    public EntityProperty Player { get; private set; }
    public List<EntityProperty> LoadedEntities { get; } = new List<EntityProperty>();
    public List<EntityProperty> UnloadedEntities { get; } = new List<EntityProperty>();
    private void Start()
    {
        InitPools();
        CelestialBodiesManager.Instance.InitCelestialBodies();
        TestSpawnPlayer();
        TestSpawnDummy();
        WorldMap.Instance.Init();

        CelestialBody planet = celestialBodiesManager.Planet;
        print(CalGravity(1e17, 1000));
        print(CalGravity(3e16, 700));
        print(CalculateHohmannTransferTime(planet.Mass, 40000, 60000));
        Time.timeScale = 1;
    }
    private void Update()
    {
        TestInput();
        //TestSpawnDummy();
        //ReferenceBody.ChunkSystem.UpdateDebug();
    }
    private void FixedUpdate()
    {
        celestialBodiesManager.UpdateCelestialBodiesOrbit();
        UpdateLoadedEntities();
        UpdateUnloadedEntities();
        celestialBodiesManager.UpdateCelestialBodiesPosition();
        referenceBody.ChunkSystem.BlockNoclip();
    }
    public int spawnId = 2;
    public bool spawnDummy;
    public float dummyAltitude;
    private void TestInput()
    {
        if (Input.GetKeyDown(KeyCode.Alpha1))
        {
            Time.timeScale = 50;
            Time.fixedDeltaTime = 0.02f * Time.timeScale;
            Player.EntityObject.rb.isKinematic = true;
        }
        else if (Input.GetKeyUp(KeyCode.Alpha1))
        {
            Time.timeScale = 1;
            Time.fixedDeltaTime = 0.02f * Time.timeScale;
            Player.EntityObject.rb.isKinematic = false;
        }
        if (Input.GetKeyDown(KeyCode.Alpha2))
        {
            Time.timeScale = 50;
            Time.fixedDeltaTime = 0.02f * Time.timeScale;
        }
        else if (Input.GetKeyUp(KeyCode.Alpha2))
        {
            Time.timeScale = 1;
            Time.fixedDeltaTime = 0.02f * Time.timeScale;
        }
        if (Input.GetKeyDown(KeyCode.F1))
            TestTeleportPlayer(celestialBodiesManager.Satellites[0]);
        else if (Input.GetKeyDown(KeyCode.F2))
            TestTeleportPlayer(celestialBodiesManager.Satellites[1]);
        else if (Input.GetKeyDown(KeyCode.F3))
            TestTeleportPlayer(celestialBodiesManager.Satellites[2]);
        else if (Input.GetKeyDown(KeyCode.F4))
            TestTeleportPlayer(celestialBodiesManager.Satellites[3]);
    }
    private void TestSpawnPlayer()
    {
        CelestialBody celestialBody = spawnId == 0 ? celestialBodiesManager.Planet : celestialBodiesManager.Satellites[spawnId - 1];
        double orbitalRadius = celestialBody.Radius + 20;
        Player = new EntityProperty("Player", 1, celestialBody.Position + new Vector3d(-orbitalRadius, 0, 0), Vector3.up * 180, new Vector3d(0, 0,
            OrbitalSpeed(celestialBodiesManager.Planet.Mass, celestialBody.OrbitalRadius - orbitalRadius) -
            OrbitalSpeed(celestialBody.Mass, orbitalRadius)),
            celestialBody);
        Player.EntityObject = testPlayer.GetComponent<EntityObject>();
        Player.MapIcon.SetColor(new Color(0.5f, 0.6f, 1f));
        //Player.EntityObject.rb.linearVelocity = ReferenceRot * ((Vector3)Player.Velocity - (Vector3)celestialBody.Velocity);
        ReferenceBody = celestialBody;
        Vector3d localPos = (Vector3d)(Quaternion.Inverse(Quaternion.Euler(ReferenceBody.Rotaion)) * (Vector3)(Player.Position - ReferenceBody.Position));
        Vector3d roundedPos = new Vector3d(Math.Round(localPos.x), Math.Round(localPos.y), Math.Round(localPos.z));
        FloatingOriginPos = roundedPos;
        Player.EntityObject.transform.position = (Vector3)(roundedPos - localPos);
        StartCoroutine(WaitLoading());
    }
    private void TestTeleportPlayer(CelestialBody celestialBody)
    {
        if (ReferenceBody == celestialBody) return;
        double orbitalRadius = celestialBody.Radius + 1000;
        Player.Position = celestialBody.Position + new Vector3d(-orbitalRadius, 0, 0);
        Player.EntityObject.rb.linearVelocity = Vector3.zero;
        ChangeRefToSat(celestialBody);
        StartCoroutine(WaitLoading());
    }
    private IEnumerator WaitLoading()
    {
        Player.EntityObject.rb.isKinematic = true;
        while (ReferenceBody.ChunkSystem.GetLoadingQueueCount(ReferenceBody.ChunkSystem.MaxLOD + 1) > 0)
        {
            yield return null;
        }
        Player.EntityObject.rb.isKinematic = false;
    }
    private void TestSpawnDummy()
    {
        if (!spawnDummy) return;
        CelestialBody celestialBody = celestialBodiesManager.Satellites[1];
        double orbitalRadius = celestialBody.Radius + dummyAltitude;
        Vector3d pos = celestialBody.Position + new Vector3d(-orbitalRadius, 0, 0);
        Vector3d velocity = new Vector3d(0, 0, OrbitalSpeed(celestialBodiesManager.Planet.Mass, celestialBody.OrbitalRadius - orbitalRadius) - 
                                               OrbitalSpeed(celestialBody.Mass, orbitalRadius));
        EntityProperty newDummy = new EntityProperty("Dummy", 1, pos, Vector3.zero, velocity);
        newDummy.EntityObject = Instantiate(objectPrefab, Instance.EntityObjects).GetComponent<EntityObject>();
        UnloadedEntities.Add(newDummy);
    }
    public float RevolvePeriod(double a, double m)
    {
        double G = 6.67430e-11;
        double t = 2 * Math.PI * Math.Sqrt(Math.Pow(a, 3) / (G * m));
        print((float)t);
        return (float)t;
    }
    private double OrbitalSpeed(double mass, double orbitalRadius)
    {
        double value = Math.Sqrt(6.67430e-11 * mass / orbitalRadius);
        return value;
    }
    private double CalGravity(double mass, double orbitalRadius)
    {
        return 6.67430e-11 * mass / (orbitalRadius * orbitalRadius);
    }
    private double CalculateHohmannTransferTime(double centralMass, double r1, double r2)
    {
        double G = 6.67430e-11;
        // 평균 전이 궤도 반지름
        double a = (r1 + r2) / 2.0;

        // 케플러 제3법칙 기반 전이 시간 (전이 궤도의 반 주기)
        double transferPeriod = Math.PI * Math.Sqrt(Math.Pow(a, 3) / (G * centralMass));

        return transferPeriod; // 초 단위
    }

    private float outerLoadingRange = 2000;
    private float innerLoadingRange = 1950;
    private void UpdateLoadedEntities()
    {
        // ReferenceBody가 위성일 때
        if (ReferenceBody.Id != 0)
        {
            // RefereceBody가 행성으로부터 받는 중력
            CelestialBody planet = celestialBodiesManager.Planet;
            Vector3d v = planet.Position - ReferenceBody.Position;
            Vector3d dir = v.normalized;
            double r = v.magnitude; // 중심으로부터의 거리
            Vector3d refA = dir * CalGravity(planet.Mass, r); // 중력 가속도
            // 플레이어
            // 좌표 업데이트
            Player.Position = ReferenceBody.Position + ReferenceRot * (Vector3)(FloatingOriginPos + Player.EntityObject.transform.position);
            Player.Velocity = (Vector3d)(ReferenceRot * Player.EntityObject.rb.linearVelocity) + ReferenceBody.Velocity;
            Vector3 surfaceVelocity = Vector3.Cross(ReferenceBody.Omega, (Vector3)(Player.Position - referenceBody.Position)); // 순간 선속도
            Player.Velocity += surfaceVelocity;
            // 중력 처리
            AccelGravityLoadedEntityInSatellite(Player, refA);

            // 플레이어 외
            for (int i = LoadedEntities.Count - 1; i >= 0; i--)
            {
                // 좌표 업데이트
                LoadedEntities[i].Position = Player.Position + ReferenceRot * (LoadedEntities[i].EntityObject.transform.position - Player.EntityObject.transform.position);
                LoadedEntities[i].Velocity = (Vector3d)(ReferenceRot * LoadedEntities[i].EntityObject.rb.linearVelocity) + ReferenceBody.Velocity;
                LoadedEntities[i].Rotation = ReferenceRot * LoadedEntities[i].EntityObject.transform.eulerAngles;
                surfaceVelocity = Vector3.Cross(ReferenceBody.Omega, (Vector3)(LoadedEntities[i].Position - referenceBody.Position)); // 순간 선속도
                LoadedEntities[i].Velocity += surfaceVelocity;

                // 플레이어와 거리 체크
                if (Vector3d.Distance(Player.Position, LoadedEntities[i].Position) > outerLoadingRange)
                {
                    UnloadEntity(LoadedEntities[i]);
                    // unloaded로 넘어가서 UpdateUnloadedEntities에서 연산됨
                }
                else
                {
                    // 중력 처리
                    AccelGravityLoadedEntityInSatellite(LoadedEntities[i], refA);
                }
            }

            // 참조 천체 고도 체크 -> ReferenceOuterRange 보다 멀어지면 참조 천체 = 행성으로 변경
            Player.SOIAltitude = Vector3d.Distance(Player.Position, ReferenceBody.Position);
            if (Player.SOIAltitude > ReferenceBody.OuterReferenceRange)
            {
                // 참조 천체 행성으로 변경 & Float Origin
                // 플레이어
                Player.EntityObject.transform.position = Vector3.zero;
                CameraControl.Instance.SetPosToPlayer();
                Player.EntityObject.rb.linearVelocity = ReferenceRot * Player.EntityObject.rb.linearVelocity;
                Player.EntityObject.rb.linearVelocity += (Vector3)ReferenceBody.Velocity;
                surfaceVelocity = Vector3.Cross(ReferenceBody.Omega, (Vector3)(Player.Position - referenceBody.Position)); // 순간 선속도
                Player.EntityObject.rb.linearVelocity += surfaceVelocity;
                Player.EntityObject.rb.angularVelocity = ReferenceBody.RotVelocity * Player.EntityObject.rb.angularVelocity;
                Player.EntityObject.rb.rotation = ReferenceRot * Player.EntityObject.rb.rotation;
                CameraControl.Instance.RotateCam(ReferenceRot);

                // 플레이어 외
                foreach (EntityProperty entity in LoadedEntities)
                {
                    entity.EntityObject.transform.position = (Vector3)(entity.Position - Player.Position);
                    entity.EntityObject.rb.linearVelocity = ReferenceRot * entity.EntityObject.rb.linearVelocity;
                    entity.EntityObject.rb.linearVelocity += (Vector3)ReferenceBody.Velocity;
                    surfaceVelocity = Vector3.Cross(ReferenceBody.Omega, (Vector3)(entity.Position - referenceBody.Position)); // 순간 선속도
                    entity.EntityObject.rb.linearVelocity += surfaceVelocity;
                    entity.EntityObject.rb.angularVelocity += ReferenceBody.RotVelocity * entity.EntityObject.rb.angularVelocity;
                    entity.EntityObject.rb.rotation = ReferenceRot * entity.EntityObject.rb.rotation;
                }

                ReferenceBody = celestialBodiesManager.Planet;
                FloatingOriginPos = Player.Position;
            }
            else
            {
                FloatingOrigin();
            }
        }
        // RefereceBody가 행성일 때
        else
        {
            // 플레이어
            // 좌표 업데이트
            Player.Position = FloatingOriginPos + Player.EntityObject.transform.position;
            Player.Velocity = (Vector3d)Player.EntityObject.rb.linearVelocity;
            // 중력 처리
            AccelGravityLoadedEntityInPlanet(Player);

            // 플레이어 외
            for (int i = LoadedEntities.Count - 1; i >= 0; i--)
            {
                // 좌표 업데이트
                LoadedEntities[i].Position = FloatingOriginPos + LoadedEntities[i].EntityObject.transform.position;
                LoadedEntities[i].Velocity = (Vector3d)LoadedEntities[i].EntityObject.rb.linearVelocity;
                LoadedEntities[i].Rotation = LoadedEntities[i].EntityObject.transform.eulerAngles;
                // 플레이어와 거리 체크
                if (Vector3d.Distance(Player.Position, LoadedEntities[i].Position) > outerLoadingRange)
                {
                    UnloadEntity(LoadedEntities[i]);
                    // unloaded로 넘어가서 UpdateUnloadedEntities에서 연산됨
                }
                else
                {
                    // 중력 처리
                    AccelGravityLoadedEntityInPlanet(LoadedEntities[i]);
                }
            }

            // SOI 천체 고도 체크 -> InnerReferenceRange 보다 가까워지면 참조 천체 = SOI 위성으로 변경
            if (Player.SOICelestialBody != null && Player.SOIAltitude < Player.SOICelestialBody.InnerReferenceRange)
            {
                ChangeRefToSat(Player.SOICelestialBody);
            }
            else
            {
                FloatingOrigin();
            }
        }
    }
    private void ChangeRefToSat(CelestialBody celestialBody)
    {
        Player.SOICelestialBody = celestialBody;
        InversedReferenceRot = Quaternion.Inverse(Quaternion.Euler(Player.SOICelestialBody.Rotaion));
        ReferenceBody = celestialBody;
        Vector3d localPos = (Vector3d)(InversedReferenceRot * (Vector3)(Player.Position - ReferenceBody.Position));
        Vector3d roundedPos = new Vector3d(Math.Round(localPos.x), Math.Round(localPos.y), Math.Round(localPos.z));
        FloatingOriginPos = roundedPos;
        // 참조 천체 위성으로 변경 & Float Origin
        // 플레이어
        Player.EntityObject.transform.position = (Vector3)(roundedPos - localPos);
        CameraControl.Instance.SetPosToPlayer();
        Player.EntityObject.rb.linearVelocity -= (Vector3)Player.SOICelestialBody.Velocity;
        Player.EntityObject.rb.linearVelocity = InversedReferenceRot * Player.EntityObject.rb.linearVelocity;
        Vector3 surfaceVelocity = Vector3.Cross(ReferenceBody.Omega, (Vector3)(Player.Position - referenceBody.Position)); // 순간 선속도
        Player.EntityObject.rb.linearVelocity -= InversedReferenceRot * surfaceVelocity;
        Quaternion inversedRotVelocity = Quaternion.Inverse(ReferenceBody.RotVelocity);
        Player.EntityObject.rb.angularVelocity = inversedRotVelocity * Player.EntityObject.rb.angularVelocity;
        Player.EntityObject.rb.rotation = InversedReferenceRot * Player.EntityObject.rb.rotation;
        CameraControl.Instance.RotateCam(InversedReferenceRot);
        // 플레이어 외
        foreach (EntityProperty entity in LoadedEntities)
        {
            entity.EntityObject.transform.position = InversedReferenceRot * (Vector3)(entity.Position - Player.Position);
            entity.EntityObject.rb.linearVelocity -= (Vector3)Player.SOICelestialBody.Velocity;
            entity.EntityObject.rb.linearVelocity = InversedReferenceRot * entity.EntityObject.rb.linearVelocity;
            surfaceVelocity = Vector3.Cross(ReferenceBody.Omega, (Vector3)(entity.Position - referenceBody.Position)); // 순간 선속도
            entity.EntityObject.rb.linearVelocity -= InversedReferenceRot * surfaceVelocity;
            entity.EntityObject.rb.angularVelocity = inversedRotVelocity * entity.EntityObject.rb.angularVelocity;
            entity.EntityObject.rb.rotation = InversedReferenceRot * entity.EntityObject.rb.rotation;
        }
    }
    private void FloatingOrigin()
    {
        Transform tf = Player.EntityObject.transform;
        if (Mathf.Abs(tf.position.x) > 2000 || Mathf.Abs(tf.position.y) > 2000 || Mathf.Abs(tf.position.z) > 2000)
        {
            Vector3 velocity = Player.EntityObject.rb.linearVelocity;
            Vector3 offset = new Vector3(-Mathf.Clamp(velocity.x, -2000, 2000), -Mathf.Clamp(velocity.y, -2000, 2000), -Mathf.Clamp(velocity.z, -2000, 2000));
            Vector3 delta = offset - tf.position;
            Vector3 roundedDelta = new Vector3(Mathf.Round(delta.x), Mathf.Round(delta.y), Mathf.Round(delta.z));
            // 플레이어
            tf.position = offset + roundedDelta - delta;
            CameraControl.Instance.SetPosToPlayer();
            // 플레이어 외
            foreach (EntityProperty entity in LoadedEntities)
            {
                entity.EntityObject.transform.position += roundedDelta;
            }
            FloatingOriginPos -= (Vector3d)roundedDelta;
        }
    }
    private void AccelGravityLoadedEntityInSatellite(EntityProperty entity, Vector3d refA)
    {
        CelestialBody planet = celestialBodiesManager.Planet;
        Vector3d gravity = new Vector3d(0, 0, 0);
        if (entity == Player)
        {
            {
                Vector3d v = planet.VectorFromPlayer;
                Vector3d dir = planet.DirFromPlayer;
                double r = planet.DisFromPlayer;
                gravity += dir * CalGravity(planet.Mass, r) - refA; // 중력 가속도 - 행성 중력 offset 적용
            }
            {
                Vector3d v = entity.SOICelestialBody.VectorFromPlayer;
                Vector3d dir = entity.SOICelestialBody.DirFromPlayer;
                double r = entity.SOICelestialBody.DisFromPlayer;
                gravity += dir * CalGravity(entity.SOICelestialBody.Mass, r); // 중력 가속도
            }
        }
        else
        {
            {
                Vector3d v = planet.Position - entity.Position;
                Vector3d dir = v.normalized;
                double r = v.magnitude; // 중심으로부터의 거리
                gravity += dir * CalGravity(planet.Mass, r) - refA; // 중력 가속도 - 행성 중력 offset 적용
            }
            {
                Vector3d v = entity.SOICelestialBody.Position - entity.Position;
                Vector3d dir = v.normalized;
                double r = v.magnitude; // 중심으로부터의 거리
                gravity += dir * CalGravity(entity.SOICelestialBody.Mass, r); // 중력 가속도
            }
        }
        // 가상힘
        Vector3 centrifugal = -Vector3.Cross(entity.SOICelestialBody.Omega, Vector3.Cross(entity.SOICelestialBody.Omega, entity.EntityObject.transform.position + (Vector3)FloatingOriginPos));
        Vector3 coriolis = -2f * Vector3.Cross(entity.SOICelestialBody.Omega, entity.EntityObject.rb.linearVelocity);

        entity.EntityObject.rb.AddForce(InversedReferenceRot * (Vector3)gravity + centrifugal + coriolis, ForceMode.Acceleration);
    }
    private void AccelGravityLoadedEntityInPlanet(EntityProperty entity)
    {
        CelestialBody planet = celestialBodiesManager.Planet;
        // SOI 체크
        // 범위 내부였을 때
        if (entity.SOICelestialBody != null)
        {
            entity.SOIAltitude = Vector3d.Distance(entity.Position, entity.SOICelestialBody.Position);
            // 범위 밖으로 나갔을 때
            if (entity.SOIAltitude >= entity.SOICelestialBody.OuterSOIRange)
            {
                entity.SOICelestialBody = null;
            }
        }
        // 범위 바깥이었을 때
        else
        {
            SearchSOI(entity);
        }

        // 중력 체크
        // 영향권 천체
        Vector3d SOIAccel = new Vector3d(0, 0, 0);
        // 타 위성
        Vector3d sumOfSatlliteAccel = new Vector3d(0, 0, 0);
        // 행성
        Vector3d planetAccel;
        if (entity == Player)
        {
            foreach (var celestialBody in celestialBodiesManager.Satellites)
            {
                Vector3d v = celestialBody.VectorFromPlayer;
                Vector3d dir = celestialBody.DirFromPlayer;
                double r = celestialBody.DisFromPlayer;
                Vector3d a = dir * CalGravity(celestialBody.Mass, r); // 중력 가속도
                if (celestialBody == entity.SOICelestialBody)
                    SOIAccel += a;
                else
                    sumOfSatlliteAccel += a;
            }
            {
                Vector3d v = planet.VectorFromPlayer;
                Vector3d dir = planet.DirFromPlayer;
                double r = planet.DisFromPlayer;
                Vector3d a = dir * CalGravity(planet.Mass, r);
                planetAccel = a;
            }
        }
        else
        {
            foreach (var celestialBody in celestialBodiesManager.Satellites)
            {
                Vector3d v = celestialBody.Position - entity.Position;
                Vector3d dir = v.normalized;
                double r = v.magnitude; // 중심으로부터의 거리
                Vector3d a = dir * CalGravity(celestialBody.Mass, r); // 중력 가속도
                if (celestialBody == entity.SOICelestialBody)
                    SOIAccel += a;
                else
                    sumOfSatlliteAccel += a;
            }
            {
                Vector3d v = planet.Position - entity.Position;
                Vector3d dir = v.normalized;
                double r = v.magnitude;
                Vector3d a = dir * CalGravity(planet.Mass, r);
                planetAccel = a;
            }
        }
        

        // 중력 적용
        // SOI 내부일 때
        if (entity.SOICelestialBody != null)
        {
            // 다른 위성 영향 고도 낮을수록 줄어듬
            float ratio = Mathf.Max(0, (float)InverseLerp(entity.SOICelestialBody.InnerSOIRange, entity.SOICelestialBody.OuterSOIRange, entity.SOIAltitude));
            Vector3d a = sumOfSatlliteAccel * ratio + planetAccel + SOIAccel;
            entity.EntityObject.rb.AddForce((Vector3)(a * entity.Mass), ForceMode.Force);
        }
        // SOI 외부일 때
        else
        {
            // 모든 천체 영향 받음
            Vector3d a = sumOfSatlliteAccel + planetAccel;
            entity.EntityObject.rb.AddForce((Vector3)(a * entity.Mass), ForceMode.Force);
        }
    }
    private void UnloadEntity(EntityProperty entity)
    {
        entity.EntityObject.gameObject.SetActive(false);
        LoadedEntities.Remove(entity);
        UnloadedEntities.Add(entity);
    }
    private void UpdateUnloadedEntities()
    {
        for (int i = UnloadedEntities.Count - 1; i >= 0; i--)
        {
            // SOI 체크
            bool isBetweenRanges = false;
            // SOI 내부일 때
            if (UnloadedEntities[i].SOICelestialBody != null)
            {
                UnloadedEntities[i].SOIAltitude = Vector3d.Distance(UnloadedEntities[i].Position, UnloadedEntities[i].SOICelestialBody.Position);
                // 범위 밖으로 나갔을 때
                if (UnloadedEntities[i].SOIAltitude >= UnloadedEntities[i].SOICelestialBody.OuterSOIRange)
                {
                    UnloadedEntities[i].SOICelestialBody = null;
                }
                // 범위 사이일 때
                else if (UnloadedEntities[i].SOIAltitude > UnloadedEntities[i].SOICelestialBody.InnerSOIRange)
                {
                    isBetweenRanges = true;
                }
            }
            // SOI 외부일 때
            else
            {
                SearchSOI(UnloadedEntities[i]);
            }

            // 가속도 적용
            CelestialBody planet = celestialBodiesManager.Planet;
            Vector3d planetA = GetGravityAccelUnloadedEntity(UnloadedEntities[i], planet);
            UnloadedEntities[i].Velocity += planetA * Time.fixedDeltaTime;
            // SOI 내부
            if (UnloadedEntities[i].SOICelestialBody != null)
            {
                // SOI 천체 중력 적용
                if (UnloadedEntities[i].SOICelestialBody != planet)
                {
                    Vector3d soiA = GetGravityAccelUnloadedEntity(UnloadedEntities[i], UnloadedEntities[i].SOICelestialBody);
                    UnloadedEntities[i].Velocity += soiA * Time.fixedDeltaTime;
                }

                // SOI 범위 사이 - 타 위성들 역 보간 적용
                if (isBetweenRanges)
                {
                    Vector3d sumA = new Vector3d(0, 0, 0);
                    foreach (var celestialBody in celestialBodiesManager.Satellites)
                    {
                        if (celestialBody != UnloadedEntities[i].SOICelestialBody)
                            sumA += GetGravityAccelUnloadedEntity(UnloadedEntities[i], celestialBody);
                    }
                    float ratio = Mathf.Max(0, (float)InverseLerp(UnloadedEntities[i].SOICelestialBody.InnerSOIRange, UnloadedEntities[i].SOICelestialBody.OuterSOIRange, UnloadedEntities[i].SOIAltitude));
                    Vector3d a = sumA * ratio;
                    UnloadedEntities[i].Velocity += a * Time.fixedDeltaTime;
                }
            }
            // SOI 외부 - 전체 천체
            else
            {
                foreach (var celestialBody in celestialBodiesManager.Satellites)
                {
                    Vector3d a = GetGravityAccelUnloadedEntity(UnloadedEntities[i], celestialBody);
                    UnloadedEntities[i].Velocity += a * Time.fixedDeltaTime;
                }
            }

            // 이동
            UnloadedEntities[i].Position += UnloadedEntities[i].Velocity * Time.fixedDeltaTime;

            // 플레이어와 거리 체크
            if (Vector3d.Distance(Player.Position, UnloadedEntities[i].Position) <= innerLoadingRange)
            {
                LoadEntity(UnloadedEntities[i]);
            }
        }
    }
    private Vector3d GetGravityAccelUnloadedEntity(EntityProperty entity, CelestialBody celestialBody)
    {
        Vector3d v = celestialBody.Position - entity.Position;
        Vector3d dir = v.normalized;
        double r = v.magnitude; // 중심으로부터의 거리
        Vector3d a = dir * CalGravity(celestialBody.Mass, r); // 중력 가속도
        return a;
    }
    private void LoadEntity(EntityProperty entity)
    {
        entity.EntityObject.gameObject.SetActive(true);
        if (referenceBody.Id == 0)
        {
            entity.EntityObject.transform.position = Player.EntityObject.transform.position + (Vector3)(entity.Position - Player.Position);
            entity.EntityObject.rb.linearVelocity = (Vector3)entity.Velocity - (Vector3)ReferenceBody.Velocity;
            entity.EntityObject.transform.eulerAngles = entity.Rotation;
        }
        else
        {
            entity.EntityObject.transform.position = Player.EntityObject.transform.position + InversedReferenceRot * (Vector3)(entity.Position - Player.Position);
            entity.EntityObject.rb.linearVelocity = InversedReferenceRot * (Vector3)(entity.Velocity - ReferenceBody.Velocity);
            Vector3 surfaceVelocity = Vector3.Cross(ReferenceBody.Omega, (Vector3)(entity.Position - referenceBody.Position)); // 순간 선속도
            entity.EntityObject.rb.linearVelocity -= InversedReferenceRot * surfaceVelocity;
            Quaternion inversedRotVelocity = Quaternion.Inverse(ReferenceBody.RotVelocity);
            entity.EntityObject.rb.angularVelocity = inversedRotVelocity.eulerAngles;
            entity.EntityObject.transform.eulerAngles = InversedReferenceRot * entity.Rotation;
        }
        UnloadedEntities.Remove(entity);
        LoadedEntities.Add(entity);
    }
    private void SearchSOI(EntityProperty entity)
    {
        // 모든 천체들 거리 체크 -> SOI 내부에 있는지 확인 minDis == 0 => OuterSOIRange고도상에 있음
        CelestialBody nearest = celestialBodiesManager.Planet;
        double minDisSqr = (nearest.Position - entity.Position).sqrMagnitude - nearest.OuterSOIRangeSqr;
        foreach (var celestialBody in celestialBodiesManager.Satellites)
        {
            double dis = (celestialBody.Position - entity.Position).sqrMagnitude - celestialBody.OuterSOIRangeSqr;
            if (dis < minDisSqr)
            {
                nearest = celestialBody;
                minDisSqr = dis;
            }
        }
        print(minDisSqr);
        // 내부로 들어왔을 때
        if (minDisSqr <= 0)
        {
            entity.SOICelestialBody = nearest;
            entity.SOIAltitude = Math.Sqrt(Math.Abs(minDisSqr)) * Math.Sign(minDisSqr) + nearest.OuterSOIRange;
        }
    }
    

    public static double InverseLerp(double a, double b, double value)
    {
        if (a == b) return 0.0; // 분모 0 방지
        return (value - a) / (b - a);
    }

    private void InitPools()
    {
        for (int i = 0; i < 17000; i++)
        {
            ChunksPool.Enqueue(new Chunk());
        }
    }
    public ConcurrentQueue<Chunk> ChunksPool { get; } = new();
    public ConcurrentQueue<Cluster> ClustersPool { get; } = new();
}

