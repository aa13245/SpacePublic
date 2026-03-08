using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static UnityEngine.GraphicsBuffer;

public class UIManager : MonoBehaviour
{
    public static UIManager Instance { get; private set; }
    private void Awake()
    {
        if (Instance == null)
            Instance = this;
    }
    private GameManager gameManager;
    private WorldMap worldMap;
    private void Start()
    {
        gameManager = GameManager.Instance;
        worldMap = WorldMap.Instance;
    }
    [field: SerializeField] public TMP_Text DebugText {  get; private set; }
    public TMP_Text speed;
    public TMP_Text targetSpeed;
    public TMP_Text altitude;
    public Image targetUI;
    public TMP_Text targetDistance;
    private void LateUpdate()
    {
        speed.text = gameManager.Player.EntityObject.rb.linearVelocity.magnitude.ToString("F1") + " m/s";
        altitude.text = System.Math.Truncate(Vector3d.Distance(gameManager.Player.Position, gameManager.ReferenceBody.Position) - gameManager.ReferenceBody.Radius) + " m/s";
        MapObject target = worldMap.Target;
        targetSpeed.text = target == null ? "0.0 m/s" :
            ((Vector3)(gameManager.Player.Velocity - (target.Kind == MapObject.ObjectKind.Object ? target.EntityProperty.Velocity : target.CelestialBody.Velocity))).magnitude.ToString("F1") + " m/s";
        if (!worldMap.WorldMapMode)
        {
            if (target != null && target.Kind == MapObject.ObjectKind.Object)
            {
                GameObject go = target.EntityProperty.EntityObject.gameObject;
                if (go.activeSelf)
                {
                    if (Camera.main.WorldToViewportPoint(go.transform.position).z < 0)
                        targetUI.gameObject.SetActive(false);
                    else
                    {
                        targetUI.gameObject.SetActive(true);
                        Vector3 pos = Camera.main.WorldToScreenPoint(go.transform.position);
                        pos.z = Mathf.Min(pos.z, 800);
                        targetUI.rectTransform.position = pos;
                        TargetDistance(target);
                    }

                }
                else
                {
                    Vector3 camPlayerVector = Camera.main.transform.position - gameManager.Player.EntityObject.transform.position;
                    Vector3d targetVector = target.EntityProperty.Position - gameManager.Player.Position - gameManager.ReferenceRot * camPlayerVector;
                    double dis = targetVector.magnitude;
                    Vector3 dir = (Vector3)targetVector.normalized;
                    dir = gameManager.InversedReferenceRot * dir;
                    Vector3 pos = Camera.main.transform.position + dir;
                    if (Camera.main.WorldToViewportPoint(pos).z < 0)
                        targetUI.gameObject.SetActive(false);
                    else
                    {
                        targetUI.gameObject.SetActive(true);
                        targetUI.rectTransform.position = Camera.main.WorldToScreenPoint(pos);
                        TargetDistance(target);
                    }
                }
            }
            else
                targetUI.gameObject.SetActive(false);
        }
        else
            targetUI.gameObject.SetActive(false);
    }
    private void TargetDistance(MapObject target)
    {
        double dis = Vector3d.Distance(gameManager.Player.Position, target.Kind == MapObject.ObjectKind.Object ? target.EntityProperty.Position : target.CelestialBody.Position);
        if (dis >= 1000)
        {
            dis /= 1000;
            targetDistance.text = dis.ToString("F1") + "km";
        }
        else
            targetDistance.text = dis.ToString("F1") + "m";
    }
}
