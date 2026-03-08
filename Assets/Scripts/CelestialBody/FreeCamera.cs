using UnityEngine;

public class FreeCamera : MonoBehaviour
{
    #region singleton
    public static FreeCamera Instance { get; private set; }
    private void Awake()
    {
        if (Instance == null)
            Instance = this;
        else
            Destroy(gameObject);
    }
    #endregion
    public float rotSpeed = 1000f;
    public float moveSpeed = 10f;

    private float rotX, rotY;
    void Update()
    {
        if (Input.GetMouseButton(1))
        {
            float mx = Input.GetAxis("Mouse X");
            float my = Input.GetAxis("Mouse Y");

            rotY += mx * rotSpeed * Time.deltaTime / Time.timeScale;
            rotX += my * rotSpeed * Time.deltaTime / Time.timeScale;

            rotX = Mathf.Clamp(rotX, -90, 90);
            transform.eulerAngles = new Vector3(-rotX, rotY, 0);
        }
        if (Input.GetKeyDown(KeyCode.LeftShift))
        {
            moveSpeed *= 2;
        }
        if (Input.GetKeyUp(KeyCode.LeftShift))
        {
            moveSpeed /= 2;
        }
        if (Input.GetKey(KeyCode.Q))
        {
            transform.position += Vector3.down * moveSpeed * Time.deltaTime;
        }
        if (Input.GetKey(KeyCode.E))
        {
            transform.position += Vector3.up * moveSpeed * Time.deltaTime;
        }
        transform.position += Quaternion.Euler(new Vector3(0, transform.eulerAngles.y, 0)) * (Vector3.forward * Input.GetAxisRaw("Vertical") + Vector3.right * Input.GetAxisRaw("Horizontal")) * moveSpeed * Time.deltaTime;
    }
}
