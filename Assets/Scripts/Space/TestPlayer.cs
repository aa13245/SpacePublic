using System.Collections.Generic;
using UnityEngine;

public class TestPlayer : EntityObject
{
    public GameObject[] models;

    private float maxRotSpeed = 5;
    private float rotAccel = 10;
    private float accel = 100;

    private bool inputH;
    private bool inputN;
    private bool inputI;
    private bool inputK;
    private bool inputJ;
    private bool inputL;
    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.H))
        {
            SetPS(Dir.Back, true);
            inputH = true;
        }
        else if (Input.GetKeyUp(KeyCode.H))
        {
            SetPS(Dir.Back, false);
            inputH = false;
        }
        if (Input.GetKeyDown(KeyCode.N))
        {
            SetPS(Dir.Forward, true);
            inputN = true;
        }
        else if (Input.GetKeyUp(KeyCode.N))
        {
            SetPS(Dir.Forward, false);
            inputN = false;
        }
        if (Input.GetKeyDown(KeyCode.I))
        {
            SetPS(Dir.Up, true);
            inputI = true;
        }
        else if (Input.GetKeyUp(KeyCode.I))
        {
            SetPS(Dir.Up, false);
            inputI = false;
        }
        if (Input.GetKeyDown(KeyCode.K))
        {
            SetPS(Dir.Down, true);
            inputK = true;
        }
        else if (Input.GetKeyUp(KeyCode.K))
        {
            SetPS(Dir.Down, false);
            inputK = false;
        }
        if (Input.GetKeyDown(KeyCode.J))
        {
            SetPS(Dir.Right, true);
            inputJ = true;
        }
        else if (Input.GetKeyUp(KeyCode.J))
        {
            SetPS(Dir.Right, false);
            inputJ = false;
        }
        if (Input.GetKeyDown(KeyCode.L))
        {
            SetPS(Dir.Left, true);
            inputL = true;
        }
        else if (Input.GetKeyUp(KeyCode.L))
        {
            SetPS(Dir.Left, false);
            inputL = false;
        }
        if (Input.GetKeyDown(KeyCode.F5))
        {
            models[0].SetActive(!models[0].activeSelf);
            models[1].SetActive(!models[1].activeSelf);
        }
    }
    private void FixedUpdate()
    {
        AccelPlayer();
        RotatePlayer();
        print(rb.linearVelocity +"/"+rb.linearVelocity.magnitude);
    }
    private void AccelPlayer()
    {
        int forward = 0;
        int up = 0;
        int right = 0;
        if (inputH) forward++;
        if (inputN) forward--;
        if (inputI) up--;
        if (inputK) up++;
        if (inputJ) right--;
        if (inputL) right++;
        rb.AddForce(transform.forward * accel * forward * rb.mass + transform.up * accel * up * rb.mass + transform.right * accel * right * rb.mass, ForceMode.Force);
    }
    private void RotatePlayer()
    {
        int pitch = 0;
        int yaw = 0;
        int roll = 0;
        if (Input.GetKey(KeyCode.W)) pitch++;
        if (Input.GetKey(KeyCode.S)) pitch--;
        if (Input.GetKey(KeyCode.A)) yaw--;
        if (Input.GetKey(KeyCode.D)) yaw++;
        if (Input.GetKey(KeyCode.Q)) roll++;
        if (Input.GetKey(KeyCode.E)) roll--;
        if (pitch == 0 && yaw == 0 && roll == 0)
        {
            rb.angularVelocity -= rb.angularVelocity * Time.fixedDeltaTime * 5;
        }
        else
        {
            Vector3 localAngularVelocity = transform.InverseTransformDirection(rb.angularVelocity);
            rb.angularVelocity +=
                (localAngularVelocity.x * pitch < maxRotSpeed ? transform.right * pitch * rotAccel * Time.fixedDeltaTime : Vector3.zero) +
                (localAngularVelocity.y * yaw < maxRotSpeed ? transform.up * yaw * rotAccel * Time.fixedDeltaTime : Vector3.zero) +
                (localAngularVelocity.z * roll < maxRotSpeed ? transform.forward * roll * rotAccel * Time.fixedDeltaTime : Vector3.zero);
        }
    }
    public ParticleSystem[] back;
    public ParticleSystem[] forward;
    public ParticleSystem[] up;
    public ParticleSystem[] down;
    public ParticleSystem[] right;
    public ParticleSystem[] left;
    private enum Dir { Back, Forward, Up, Down, Right, Left };
    private Dictionary<Dir, ParticleSystem[]> particleSystems;
    private void Start()
    {
        particleSystems = new Dictionary<Dir, ParticleSystem[]>
        {
            { Dir.Back, back },
            { Dir.Forward, forward },
            { Dir.Up, up },
            { Dir.Down, down },
            { Dir.Right, right },
            { Dir.Left, left }
        };
    }
    private void SetPS(Dir dir, bool value)
    {
        foreach (var ps in particleSystems[dir])
        {
            if (value)
                ps.Play();
            else
                ps.Stop();
        }
    }
}
