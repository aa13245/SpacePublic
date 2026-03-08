using UnityEngine;
using UnityEngine.UI;

public class MapIcon : MonoBehaviour
{
    [field: SerializeField] public MapObject MapObject {  get; private set; }
    public RectTransform ObjectIcon { get; private set; }
    private Image image;
    private WorldMap worldMap;
    private Color color = Color.white;
    private void Start()
    {
        worldMap = WorldMap.Instance;
        ObjectIcon = Instantiate(worldMap.ObjectIconPrefab, worldMap.Canvas.transform).GetComponent<RectTransform>();
        image = ObjectIcon.GetComponent<Image>();
        ObjectIcon.GetComponent<Button>().onClick.AddListener(OnClick);
    }
    public void SetColor(Color color)
    {
        this.color = color;
    }
    // Update is called once per frame
    void Update()
    {
        Camera cam = WorldMap.Instance.WorldMapCamera;
        Vector3 screenPos = cam.WorldToScreenPoint(transform.position);
        if (screenPos.z > 0)
        {
            ObjectIcon.gameObject.SetActive(true);
            screenPos.z = Mathf.Min(screenPos.z, 800);
            ObjectIcon.position = screenPos;
            Color color = this.color;
            float dis = Vector3.Distance(transform.position, cam.transform.position);
            float a = -10f * (dis - 50) * WorldMap.Instance.Scale + 1;
            color.a = a;
            image.color = color;
        }
        else
        {
            ObjectIcon.gameObject.SetActive(false);
        }
    }
    private void OnDisable()
    {
        ObjectIcon.gameObject.SetActive(false);
    }
    private void OnDestroy()
    {
        Destroy(ObjectIcon.gameObject);
    }
    public void OnClick()
    {
        worldMap.FocusedTf = transform;
    }
}
