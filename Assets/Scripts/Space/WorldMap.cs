using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static GameManager;

public class WorldMap : MonoBehaviour
{
    public static WorldMap Instance { get; private set; }
    private void Awake()
    {
        Instance = this;
    }
    [field: SerializeField] public Transform CameraAxis { get; private set; }
    [field: SerializeField] public Transform CameraTf {  get; private set; }
    [field: SerializeField] public CanvasScaler Canvas { get; private set; }
    [field: SerializeField] public Camera WorldMapCamera {  get; private set; }
    [field: SerializeField] public GameObject ObjectIconPrefab { get; private set; }
    [field: SerializeField] public GameObject LineRendererPrefab { get; private set; }
    [field: SerializeField] public float Scale { get; private set; } = 0.001f;
    public bool WorldMapMode { get; private set; }

    public float rotSpeed = 2000f;
    private float rotX = -25, rotY;

    public float zoomSpeed = 2f;
    public float minDistance = 1f;
    public float maxDistance = 10000f;
    private float camDis;

    public RectTransform targetUI;
    public TMP_Text targetDistance;
    public MapObject Target {  get; private set; }
    private Transform focusedTf;
    public Transform FocusedTf
    {
        set
        {
            if (value == focusedTf)
                Target = value.GetComponent<MapObject>();
            focusedTf = value;
        }
        get => focusedTf;
    }
    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.M))
        {
            WorldMapMode = !WorldMapMode;
            GameManager.Instance.MapObjects.gameObject.SetActive(WorldMapMode);
            CameraControl.Instance.ChangeCamera(WorldMapMode);
            ChangeMode();
        }
        if (WorldMapMode)
        {
            // È¸Àü
            if (Input.GetMouseButton(1))
            {
                float mx = Input.GetAxis("Mouse X");
                float my = Input.GetAxis("Mouse Y");

                rotY += mx * rotSpeed * Time.unscaledDeltaTime;
                rotX += my * rotSpeed * Time.unscaledDeltaTime;

                rotX = Mathf.Clamp(rotX, -90, 90);
                CameraAxis.eulerAngles = new Vector3(-rotX, rotY, 0);
            }
            // ÁÜ
            float ms = Input.GetAxis("Mouse ScrollWheel");
            if (ms != 0)
            {
                float zoomAmount = ms * zoomSpeed * -camDis;
                float distance = camDis + zoomAmount;
                distance = Mathf.Clamp(distance, -maxDistance, -minDistance);
                camDis = distance;
            }
            // Æ÷Ä¿½Ì º¯°æ
            if (Input.GetMouseButtonDown(0) && !(EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()))
            {
                Ray ray = WorldMapCamera.ScreenPointToRay(Input.mousePosition);
                if (Physics.Raycast(ray, out RaycastHit hitInfo, float.MaxValue, 1 << LayerMask.NameToLayer("MapCelestialBody")))
                {
                    FocusedTf = hitInfo.transform;
                    camDis = Mathf.Min(camDis, -FocusedTf.localScale.x);
                }
                else
                {
                    if (clickedVoid)
                        Target = null;
                    else
                        StartCoroutine(ClickVoidTimer());
                }
            }
            float switchingSpeed = 10;
            CameraAxis.position += (FocusedTf.position - CameraAxis.position) * Time.unscaledDeltaTime * switchingSpeed;
            CameraTf.localPosition = new Vector3(CameraTf.localPosition.x, CameraTf.localPosition.y, CameraTf.localPosition.z + (camDis - CameraTf.localPosition.z) * Time.unscaledDeltaTime * switchingSpeed);
        }
    }
    private bool clickedVoid;
    private IEnumerator ClickVoidTimer()
    {
        clickedVoid = true;
        yield return new WaitForSecondsRealtime(1);
        clickedVoid = false;
    }
    public void Init()
    {
        camDis = CameraTf.transform.localPosition.z;
        CelestialBody planet = CelestialBodiesManager.Instance.Planet;
        planet.MapObject.transform.localScale = Vector3.one * (planet.AtmosphereAltitude + planet.Radius) * 2 * Scale;
        foreach (CelestialBody satellite in CelestialBodiesManager.Instance.Satellites)
        {
            satellite.MapObject.transform.localScale = Vector3.one * (satellite.AtmosphereAltitude + satellite.Radius) * 2 * Scale;
        }
        FocusedTf = planet.MapObject.transform;
        OrbitLineRenderer();
    }
    private void ChangeMode()
    {
        if (WorldMapMode)
        {
            Shader.SetGlobalInt("_WorldMapMode", 1);
            CelestialBody planet = CelestialBodiesManager.Instance.Planet;
            planet.ChunkSystem.maxLodChunks.parent = planet.MapObject.transform;
            planet.ChunkSystem.maxLodChunks.transform.localPosition = Vector3.zero;
            planet.ChunkSystem.maxLodChunks.transform.localEulerAngles = Vector3.zero;
            planet.ChunkSystem.maxLodChunks.transform.localScale = Vector3.one * Scale / planet.MapObject.transform.localScale.x;
            foreach (CelestialBody satellite in CelestialBodiesManager.Instance.Satellites)
            {
                satellite.ChunkSystem.maxLodChunks.parent = satellite.MapObject.transform;
                satellite.ChunkSystem.maxLodChunks.transform.localPosition = Vector3.zero;
                satellite.ChunkSystem.maxLodChunks.localEulerAngles = Vector3.zero;
                satellite.ChunkSystem.maxLodChunks.transform.localScale = Vector3.one * Scale / satellite.MapObject.transform.localScale.x;
            }
        }
        else
        {
            Shader.SetGlobalInt("_WorldMapMode", 0);
            CelestialBody planet = CelestialBodiesManager.Instance.Planet;
            planet.ChunkSystem.maxLodChunks.parent = planet.ChunkSystem.transform;
            planet.ChunkSystem.maxLodChunks.transform.localPosition = Vector3.zero;
            planet.ChunkSystem.maxLodChunks.transform.localEulerAngles = Vector3.zero;
            planet.ChunkSystem.maxLodChunks.transform.localScale = Vector3.one;
            foreach (CelestialBody satellite in CelestialBodiesManager.Instance.Satellites)
            {
                satellite.ChunkSystem.maxLodChunks.parent = satellite.ChunkSystem.transform;
                satellite.ChunkSystem.maxLodChunks.transform.localPosition = Vector3.zero;
                satellite.ChunkSystem.maxLodChunks.localEulerAngles = Vector3.zero;
                satellite.ChunkSystem.maxLodChunks.transform.localScale = Vector3.one;
            }
        }
    }
    private void OrbitLineRenderer()
    {
        foreach (CelestialBody body in CelestialBodiesManager.Instance.Satellites)
        {
            body.OrbitLine.transform.localScale = Vector3.one * (float)(body.OrbitalRadius * 2 * Scale);
            body.OrbitLine.Radius = (float)(50000000 * Scale / (body.OrbitalRadius * 2));
            body.OrbitLine.Rebuild();
            body.OrbitLine.transform.rotation = body.OrbitalQuat;
            MeshFilter meshFilter = body.OrbitLine.GetComponent<MeshFilter>();
            meshFilter.sharedMesh = Instantiate(meshFilter.sharedMesh);
        }
    }
    private void LateUpdate()
    {
        if (!WorldMapMode) return;
        WorldMapUpdate();
    }
    private void WorldMapUpdate()
    {
        GameManager gameManager = GameManager.Instance;
        EntityProperty player = gameManager.Player;
        List<CelestialBody> satellites = CelestialBodiesManager.Instance.Satellites;
        List<EntityProperty> loadedObjects = gameManager.LoadedEntities;
        List<EntityProperty> unLoadedObjects = gameManager.UnloadedEntities;


        Vector3d pos = player.Position;
        player.MapIcon.transform.position = new Vector3((float)(pos.x * Scale), (float)(pos.y * Scale), (float)(pos.z * Scale));
        for (int i = 0; i < loadedObjects.Count; i++)
        {
            pos = loadedObjects[i].Position;
            loadedObjects[i].MapIcon.transform.position = new Vector3((float)(pos.x * Scale), (float)(pos.y * Scale), (float)(pos.z * Scale));
        }
        for (int i = 0; i < unLoadedObjects.Count; i++)
        {
            pos = unLoadedObjects[i].Position;
            unLoadedObjects[i].MapIcon.transform.position = new Vector3((float)(pos.x * Scale), (float)(pos.y * Scale), (float)(pos.z * Scale));
        }
        for (int i = 0; i < satellites.Count; i++)
        {
            CelestialBody satellite = satellites[i];
            pos = satellite.Position;
            satellite.MapObject.transform.position = new Vector3((float)(pos.x * Scale), (float)(pos.y * Scale), (float)(pos.z * Scale));
            satellite.MapObject.transform.eulerAngles = satellite.Rotaion;
            satellite.OrbitLine.transform.rotation = Quaternion.AngleAxis(satellite.OrbitalCurrentTime / satellite.OrbitalPeriod * 360 + 180, satellite.OrbitalQuat * Vector3.down) * satellite.OrbitalQuat;
        }
        CelestialBody planet = CelestialBodiesManager.Instance.Planet;
        planet.MapObject.transform.eulerAngles = planet.Rotaion;

        if (Target == null)
        {
            targetUI.gameObject.SetActive(false);
        }
        else if (Target.Kind == MapObject.ObjectKind.CelestialBody)
        {
            float dis = (Target.transform.position - CameraTf.position).magnitude;
            Vector3 viewPos = WorldMapCamera.WorldToViewportPoint(Target.transform.position);
            if (viewPos.z < 0)
            {
                targetUI.gameObject.SetActive(false);
            }
            else
            {
                targetUI.gameObject.SetActive(true);
                float radius = Target.transform.localScale.x / 2;
                float viewHeightRatio = radius / (dis * Mathf.Tan(WorldMapCamera.fieldOfView * 0.5f * Mathf.Deg2Rad));
                float pixelSize = viewHeightRatio * Canvas.referenceResolution.y;
                Vector3 targetPos = WorldMapCamera.WorldToScreenPoint(Target.transform.position);
                targetPos.z = Mathf.Min(targetPos.z, 800);
                targetUI.position = targetPos;
                targetUI.sizeDelta = new Vector2(pixelSize, pixelSize);
                TargetDistance(Target);
            }

        }
        else
        {
            if (Target.EntityProperty.MapIcon.ObjectIcon.gameObject.activeSelf)
            {
                targetUI.gameObject.SetActive(true);
                targetUI.position = Target.EntityProperty.MapIcon.ObjectIcon.position;
                targetUI.sizeDelta = new Vector2(42, 42);
                TargetDistance(Target);
            }
            else
                targetUI.gameObject.SetActive(false);
        }
    }
    private void TargetDistance(MapObject target)
    {
        double dis = Vector3d.Distance(GameManager.Instance.Player.Position, target.Kind == MapObject.ObjectKind.Object ? target.EntityProperty.Position : target.CelestialBody.Position);
        if (dis >= 1000)
        {
            dis /= 1000;
            targetDistance.text = dis.ToString("F1") + "km";
        }
        else
            targetDistance.text = dis.ToString("F1") + "m";
    }
}
