using UnityEngine;

public class Atmosphere : MonoBehaviour
{
    public Transform cameras;
    public Transform directionalLight;
    public Renderer rend;
    public Renderer mapObjRend;
    public Color dayColor;
    public Color sunsetColor;
    public Color nightColor;
    private MaterialPropertyBlock materialPropertyBlock;
    private CelestialBody celestialBody;

    public void Init(CelestialBody celestialBody)
    {
        this.celestialBody = celestialBody;
        transform.localScale = Vector3.one * (celestialBody.Radius + celestialBody.AtmosphereAltitude) * 2;

        materialPropertyBlock = new MaterialPropertyBlock();
        rend.GetPropertyBlock(materialPropertyBlock);
        materialPropertyBlock.SetColor("_DayColor", dayColor);
        materialPropertyBlock.SetColor("_SunsetColor", sunsetColor);
        materialPropertyBlock.SetColor("_NightColor", nightColor);
        materialPropertyBlock.SetFloat("_PlanetRadius", celestialBody.Radius);
        materialPropertyBlock.SetFloat("_AtmosphereAltitude", celestialBody.AtmosphereAltitude);
        materialPropertyBlock.SetFloat("_AltitudeRatio", float.MaxValue);
        rend.SetPropertyBlock(materialPropertyBlock);

        MaterialPropertyBlock mapObjPropertyBlock = new();
        mapObjPropertyBlock.SetColor("_DayColor", dayColor);
        mapObjPropertyBlock.SetFloat("_PlanetRadius", celestialBody.Radius * WorldMap.Instance.Scale);
        print(WorldMap.Instance.Scale);
        mapObjPropertyBlock.SetFloat("_AtmosphereAltitude", celestialBody.AtmosphereAltitude * WorldMap.Instance.Scale);
        mapObjPropertyBlock.SetFloat("_AltitudeRatio", float.MaxValue);
        mapObjRend.SetPropertyBlock(mapObjPropertyBlock);
    }
    public void SetProps(float scale, float degreeFromSun = -1, float altitudeRatio = -1)
    {
        materialPropertyBlock.SetFloat("_Scale", scale);
        if (degreeFromSun != -1 && altitudeRatio != -1)
        {
            float x = Mathf.Clamp(180 - degreeFromSun, 90, 120);
            float sunsetRatio = 0.02f * Mathf.Pow(x - 90, 2);
            materialPropertyBlock.SetFloat("_SunsetScale", sunsetRatio);
            materialPropertyBlock.SetFloat("_AltitudeRatio", altitudeRatio);
        }
        rend.SetPropertyBlock(materialPropertyBlock);
    }
    public void Exit()
    {
        materialPropertyBlock.SetFloat("_AltitudeRatio", float.MaxValue);
        rend.SetPropertyBlock(materialPropertyBlock);
    }
}