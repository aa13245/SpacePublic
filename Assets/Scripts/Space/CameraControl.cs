using System.Collections;
using UnityEngine;

public class CameraControl : MonoBehaviour
{
    #region singleton
    public static CameraControl Instance { get; private set; }
    private void Awake()
    {
        if (Instance == null)
            Instance = this;
        else
            Destroy(gameObject);
    }
    #endregion
    public float rotSpeed = 2000f;
    public float zoomSpeed = 2f;
    public float minDistance = 0;
    public float maxDistance = 100000f;
    public Transform playerTf;
    public Transform cameraTf;
    public Transform sunTf;
    public Transform directionalLight;
    public Transform starsTf;
    public ParticleSystemRenderer starsRenderer;
    public Material playerMat;
    private GameManager gameManager;

    private enum CamMode { Local, World };
    private bool modeChanging;
    private CamMode camMode;
    private float changeTime = 1f;
    private float changeValue;

    private float rotX, rotY;
    private float deltaY;
    private CelestialBody refBody;
    private float camDis;
    private bool firstPersonView;
    private void Start()
    {
        gameManager = GameManager.Instance;
        camDis = cameraTf.transform.localPosition.z;
    }
    public void SetPosToPlayer()
    {
        transform.position = playerTf.position;
    }
    void Update()
    {
        if (refBody == null) refBody = gameManager.ReferenceBody;
        if (Input.GetKeyDown(KeyCode.V))
        {
            ChangeCamMode();
        }

        if (!worldMapMode)
        {
            SetPosToPlayer();
            if (Input.GetMouseButton(1))
            {
                float mx = Input.GetAxis("Mouse X");
                float my = Input.GetAxis("Mouse Y");

                deltaY = mx * rotSpeed * Time.unscaledDeltaTime;
                rotX += my * rotSpeed * Time.unscaledDeltaTime;

                rotX = Mathf.Clamp(rotX, -89, 89);
            }
            else
                deltaY = 0;
            float ms = Input.GetAxis("Mouse ScrollWheel");
            if (ms != 0)
            {
                if (ms > 0)
                {
                    // 1ÀÎÄª º¯°æ
                    if (camDis > -1)
                    {
                        camDis = 0;
                        ChangeFirstPersonView(true);
                    }
                }
                else
                {
                    // 3ÀÎÄª º¯°æ
                    if (camDis == 0)
                    {
                        camDis = -1;
                        ChangeFirstPersonView(false);
                    }
                }
                float zoomAmount = ms * zoomSpeed * - camDis;
                float distance = camDis + zoomAmount;
                distance = Mathf.Clamp(distance, -maxDistance, -minDistance);
                camDis = distance;
            }
            float switchingSpeed = 10;
            cameraTf.localPosition = new Vector3(cameraTf.localPosition.x, cameraTf.localPosition.y, cameraTf.localPosition.z + (camDis - cameraTf.localPosition.z) * Time.unscaledDeltaTime * switchingSpeed);
            if (Physics.Raycast(transform.position, cameraTf.position - transform.position, out RaycastHit hitInfo, -cameraTf.localPosition.z - 0.3f, 1 << LayerMask.NameToLayer("LOD0")))
            {
                if (hitInfo.distance > cameraTf.localPosition.z)
                    cameraTf.localPosition = new Vector3(cameraTf.localPosition.x, cameraTf.localPosition.y, -hitInfo.distance + 0.3f);
            }
            playerMat.SetFloat("_DitherValue", Mathf.Min(1, -cameraTf.localPosition.z));
        }

        Vector3 upDir = Vector3.zero;
        if (camMode == CamMode.Local)
        {
            Vector3 playerLocalPos = playerTf.position - refBody.transform.position;
            upDir = playerLocalPos.normalized;
            if (modeChanging)
            {
                if (changeValue > 0)
                {
                    changeValue -= Time.unscaledDeltaTime;
                    upDir = Vector3.Lerp(upDir, Vector3.up, changeValue);
                }
                else
                {
                    refBody = gameManager.ReferenceBody;
                    modeChanging = false;
                }
            }
        }
        else if (camMode == CamMode.World)
        {
            upDir = Vector3.up;
            if (modeChanging)
            {
                if (changeValue < changeTime)
                {
                    changeValue += Time.unscaledDeltaTime;
                    Vector3 playerLocalPos = playerTf.position - refBody.transform.position;
                    upDir = playerLocalPos.normalized;
                    upDir = Vector3.Lerp(upDir, Vector3.up, changeValue);
                }
                else
                {
                    refBody = gameManager.ReferenceBody;
                    modeChanging = false;
                }
            }
        }

        transform.rotation = Quaternion.LookRotation(transform.forward, upDir);
        transform.rotation = Quaternion.AngleAxis(deltaY, upDir) * Quaternion.LookRotation(Quaternion.AngleAxis(90 - rotX, transform.right) * upDir, upDir);
        WheelClick();
        SetSun();
    }
    private bool clickedWheel;
    float localRotX = 0f;
    float localRotY = 0f;
    private void WheelClick()
    {
        if (Input.GetMouseButton(2))
        {
            float mx = Input.GetAxis("Mouse X");
            float my = Input.GetAxis("Mouse Y");
            if (Input.GetMouseButtonDown(2) && mx == 0 && my == 0)
            {
                if (!clickedWheel)
                {
                    clickedWheel = true;
                    StartCoroutine(WheelClickTimer());
                }
                else
                {
                    localRotX = 0;
                    localRotY = 0;
                    cameraTf.localEulerAngles = Vector3.zero;
                }
            }
            else
            {
                localRotY += mx * rotSpeed * Time.unscaledDeltaTime;
                localRotX += my * rotSpeed * Time.unscaledDeltaTime;

                localRotX = Mathf.Clamp(localRotX, -90, 90);
                cameraTf.localEulerAngles = new Vector3(-localRotX, localRotY, 0);
            }
        }
    }
    private IEnumerator WheelClickTimer()
    {
        yield return new WaitForSecondsRealtime(1);
        clickedWheel = false;
    }
    public void ChangeFirstPersonView(bool value)
    {
        firstPersonView = value;
        if (value)
        {
            
        }
        else
        {

        }
    }
    public void ChangeCamMode(bool force = false)
    {
        if (camMode == CamMode.Local)
        {
            if (!modeChanging || force)
            {
                camMode = CamMode.World;
                modeChanging = true;
            }
        }
        else if (camMode == CamMode.World)
        {
            if (!modeChanging && gameManager.ReferenceBody.Id != 0)
            {
                camMode = CamMode.Local;
                modeChanging = true;
            }
        }
    }
    public void RotateCam(Quaternion quat)
    {
        if (camMode == CamMode.Local)
            ChangeCamMode(true);
        transform.rotation = quat * transform.rotation;
        SetSun();
    }
    public void OffsetRotate(Quaternion quat)
    {
        if (camMode == CamMode.World)
            transform.transform.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.Inverse(quat), Time.deltaTime) * transform.rotation;
    }
    public void SetSun()
    {
        if (!worldMapMode)
        {
            sunTf.position = cameraTf.position - directionalLight.transform.forward * 1000000;
            starsTf.position = cameraTf.position;
            starsTf.rotation = Quaternion.LookRotation(directionalLight.transform.forward);
        }
        else
        {
            sunTf.position = WorldMap.Instance.CameraTf.position + Vector3.back * 1000000;
            starsTf.position = WorldMap.Instance.CameraTf.position;
            starsTf.rotation = Quaternion.LookRotation(Vector3.forward);
        }
    }
    private void LateUpdate()
    {
        SetBackgroundProps();
    }
    private bool worldMapMode;
    private void SetBackgroundProps()
    {
        if (!worldMapMode)
        {
            CelestialBody referenceBody = gameManager.ReferenceBody;
            Vector3 camPos = ((Vector3)gameManager.FloatingOriginPos + cameraTf.position);
            float camAltitude = camPos.magnitude - referenceBody.Radius;

            Vector3 sunDir = -directionalLight.forward;
            float degreeFromSun = Vector3.Angle(camPos.normalized, sunDir);
            float altitudeRatio = Mathf.Max(camAltitude / referenceBody.AtmosphereAltitude, 0);

            // Atmosphere
            CelestialBody planet = gameManager.celestialBodiesManager.Planet;
            if (planet.Atmosphere != null) planet.Atmosphere.SetProps(planet.transform.localScale.x);
            foreach (CelestialBody each in gameManager.celestialBodiesManager.Satellites)
                if (each.Atmosphere != null)
                {
                    if (each == gameManager.ReferenceBody) each.Atmosphere.SetProps(each.transform.localScale.x, degreeFromSun, altitudeRatio);
                    else each.Atmosphere.SetProps(each.transform.localScale.x);
                }

            // Stars
            starsRenderer.material.SetVector("_SunDir", sunDir);
            starsRenderer.material.SetFloat("_AltitudeRatio", altitudeRatio);
            starsRenderer.material.SetFloat("_DegreeFromSun", degreeFromSun);
        }
        else
        {
            starsRenderer.material.SetFloat("_AltitudeRatio", 1);
        }
    }
    public void ChangeCamera(bool worldMapMode)
    {
        this.worldMapMode = worldMapMode;
        cameraTf.gameObject.SetActive(!worldMapMode);
        starsTf.localPosition = Vector3.zero;
    }
}
