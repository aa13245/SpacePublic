using System.Collections.Generic;
using UnityEngine;

public class CelestialBodiesManager : MonoBehaviour
{
    public static CelestialBodiesManager Instance { get; private set; }
    public GameManager gameManager;
    public Transform directionalLight;
    private void Awake()
    {
        if (Instance == null)
            Instance = this;
    }
    [field: SerializeField] public CelestialBody Planet { get; private set; }
    [field: SerializeField] public List<CelestialBody> Satellites { get; private set; }
    public void InitCelestialBodies()
    {
        Planet.Init();
        foreach (var each in Satellites)
            each.Init();
    }
    public void UpdateCelestialBodiesOrbit()
    {
        GameManager.EntityProperty player = gameManager.Player;
        // 위성
        for (int i = 0; i < Satellites.Count; i++)
        {
            CelestialBody satellite = Satellites[i];
            satellite.OrbitalCurrentTime += Time.fixedDeltaTime;
            satellite.OrbitalCurrentTime %= satellite.OrbitalPeriod;
            // 궤도상 각도 (라디안)
            float angle = (2 * Mathf.PI / satellite.OrbitalPeriod) * satellite.OrbitalCurrentTime;
            // 위치 계산
            double x = satellite.OrbitalRadius * Mathf.Cos(angle);
            double z = satellite.OrbitalRadius * Mathf.Sin(angle);
            satellite.Position = satellite.OrbitalQuat * new Vector3d(x, 0, z);
            satellite.Velocity = satellite.OrbitalQuat * new Vector3d(-Mathf.Sin(angle) * satellite.Speed, 0f, Mathf.Cos(angle) * satellite.Speed);
            // 플레이어 상대 정보
            satellite.VectorFromPlayer = satellite.Position - player.Position;
            satellite.DirFromPlayer = satellite.VectorFromPlayer.normalized;
            satellite.DisFromPlayer = satellite.VectorFromPlayer.magnitude;
            // 자전
            satellite.RotationCurrentTime += Time.fixedDeltaTime;
            satellite.RotationCurrentTime %= satellite.RotationPeriod;
            satellite.Rotaion = -Vector3.up * satellite.RotationCurrentTime / satellite.RotationPeriod * 360;
            if (satellite == gameManager.ReferenceBody)
            {
                gameManager.ReferenceRot = Quaternion.Euler(satellite.Rotaion);
                gameManager.InversedReferenceRot = Quaternion.Inverse(gameManager.ReferenceRot);
            }
        }
        // 행성
        {
            // 플레이어 상대 정보
            Planet.VectorFromPlayer = Planet.Position - player.Position;
            Planet.DirFromPlayer = Planet.VectorFromPlayer.normalized;
            Planet.DisFromPlayer = Planet.VectorFromPlayer.magnitude;
            // 자전
            Planet.RotationCurrentTime += Time.fixedDeltaTime;
            Planet.RotationCurrentTime %= Planet.RotationPeriod;
            Planet.Rotaion = -Vector3.up * Planet.RotationCurrentTime / Planet.RotationPeriod * 360;
            if (Planet == gameManager.ReferenceBody)
            {
                gameManager.ReferenceRot = Quaternion.identity;
                gameManager.InversedReferenceRot = Quaternion.identity;
            }
        }
    }
    private Vector3 referenceBodyPosition = Vector3.zero;
    public void UpdateCelestialBodiesPosition()
    {
        GameManager.EntityProperty player = gameManager.Player;
        CelestialBody referenceBody = gameManager.ReferenceBody;
        Transform cameraTf = CameraControl.Instance.cameraTf.transform;
        // 위성
        for (int i = 0; i < Satellites.Count; i++)
        {
            CelestialBody satellite = Satellites[i];
            Transform satelliteTf = satellite.transform;

            // Scaled Rendering
            // 카메라 상대 정보
            Vector3d vectorFromCam;
            Vector3d dirFromCam;
            double disFromCam;

            // 천체 레퍼런스 좌표계
            if (referenceBody.Id != 0)
            {
                if (satellite == referenceBody)
                {
                    satelliteTf.position = -(Vector3)gameManager.FloatingOriginPos;
                    satelliteTf.localEulerAngles = Vector3.zero;
                    if (satelliteTf.localScale != Vector3.one) satelliteTf.localScale = Vector3.one;
                    CameraControl.Instance.OffsetRotate(satellite.RotVelocity);
                    continue;
                }
                // 자전 대신 위치를 반대방향으로 이동
                // (플레이어 -> 천체) 벡터를 회전
                Vector3d originalPos = satellite.VectorFromPlayer;
                Vector3 originalDir = (Vector3)originalPos.normalized;
                double originalDis = originalPos.magnitude;

                Vector3 transformedDir = gameManager.InversedReferenceRot * originalDir;
                Vector3d transformedPos = (Vector3d)transformedDir * originalDis;
                // 자전 rot값 설정
                satelliteTf.localEulerAngles = gameManager.InversedReferenceRot.eulerAngles + satellite.Rotaion;
                // 카메라 벡터 추가
                vectorFromCam = transformedPos + (player.EntityObject.transform.position - cameraTf.position);
                dirFromCam = vectorFromCam.normalized;
                disFromCam = vectorFromCam.magnitude;
                // 조명
                if (!WorldMap.Instance.WorldMapMode)
                    directionalLight.eulerAngles = gameManager.InversedReferenceRot.eulerAngles;
                else
                    directionalLight.eulerAngles = Vector3.zero;
            }
            else
            {
                vectorFromCam = satellite.VectorFromPlayer + (player.EntityObject.transform.position - cameraTf.position);
                dirFromCam = vectorFromCam.normalized;
                disFromCam = vectorFromCam.magnitude;
                // 자전 rot값 설정
                satellite.transform.eulerAngles = satellite.Rotaion;
                // 조명
                directionalLight.eulerAngles = Vector3.zero;
            }
            if (disFromCam <= 10000)
            {
                satelliteTf.position = (Vector3)(satellite.Position - player.Position) + player.EntityObject.transform.position;
                if (satelliteTf.localScale != Vector3.one) satelliteTf.localScale = Vector3.one;
            }
            else
            {
                double x = disFromCam - 10000;
                float y = (float)(1000000f * x / (x + 1000000f));
                float dis = y + 10000;
                float ratio = (float)(dis / disFromCam);
                satelliteTf.position = (Vector3)(dirFromCam * dis) + cameraTf.position;
                satelliteTf.localScale = new Vector3(ratio, ratio, ratio);
            }
        }
        // 행성
        {
            Transform planetTf = Planet.transform;

            // Scaled Rendering
            // 카메라 상대 정보
            Vector3d vectorFromCam = Planet.VectorFromPlayer + (player.EntityObject.transform.position - cameraTf.position);
            Vector3d dirFromCam = vectorFromCam.normalized;
            double disFromCam = vectorFromCam.magnitude;
            // 천체 레퍼런스 좌표계
            if (referenceBody.Id != 0)
            {
                // 자전 대신 위치를 반대방향으로 이동
                // (플레이어 -> 천체) 벡터를 회전
                Vector3d originalPos = Planet.VectorFromPlayer;
                Vector3 originalDir = (Vector3)originalPos.normalized;
                double originalDis = originalPos.magnitude;

                Vector3 transformedDir = gameManager.InversedReferenceRot * originalDir;
                Vector3d transformedPos = (Vector3d)transformedDir * originalDis;
                // 자전 rot값 설정
                Planet.transform.localEulerAngles = gameManager.InversedReferenceRot.eulerAngles + Planet.Rotaion;
                // 카메라 벡터 추가
                vectorFromCam = transformedPos + (player.EntityObject.transform.position - cameraTf.position);
                dirFromCam = vectorFromCam.normalized;
                disFromCam = vectorFromCam.magnitude;
            }
            else
            {
                vectorFromCam = Planet.VectorFromPlayer + (player.EntityObject.transform.position - cameraTf.position);
                dirFromCam = vectorFromCam.normalized;
                disFromCam = vectorFromCam.magnitude;
                // 자전 rot값 설정
                planetTf.eulerAngles = Planet.Rotaion;
            }

            if (disFromCam <= 10000)
            {
                planetTf.position = (Vector3)(Planet.Position - player.Position) + player.EntityObject.transform.position;
                if (planetTf.localScale != Vector3.one) planetTf.localScale = Vector3.one;
            }
            else
            {
                double x = disFromCam - 10000;
                float y = (float)(1000000f * x / (x + 1000000f));
                float dis = y + 10000;
                float ratio = (float)(dis / disFromCam);
                planetTf.position = (Vector3)(dirFromCam * dis) + cameraTf.position;
                planetTf.localScale = new Vector3(ratio, ratio, ratio);
            }
        }
        if (referenceBody.ChunkSystem.transform.position != referenceBodyPosition)
        {
            PlantsManager.Instance.ShiftPos(referenceBody.ChunkSystem.transform.position - referenceBodyPosition);
            referenceBodyPosition = referenceBody.ChunkSystem.transform.position;
            Shader.SetGlobalVector("_PlanetCenter", referenceBodyPosition);
        }
    }
}
