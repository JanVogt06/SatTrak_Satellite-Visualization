using System.Collections.Generic;
using UnityEngine;

public class MainMenuSatelliteSpawner : MonoBehaviour
{
    [Tooltip("Models below StreamingAssets, loaded on start")]
    public string[] satelliteModelFiles;
    public int satelliteCount = 6;
    public float radius = 20f;
    public float heightRange = 5f;
    public float rotationSpeed = 30f;
    public float forwardOffset = 30f;

    private List<GameObject> satellites = new();
    private List<Vector3> rotationAxes = new();

    void Start()
    {
        SpawnSatellitesInFrontCircle();
    }

    void Update()
    {
        for (int i = 0; i < satellites.Count; i++)
        {
            var sat = satellites[i];
            if (sat != null)
            {

                sat.transform.Rotate(rotationAxes[i] * rotationSpeed * Time.deltaTime, Space.Self);
            }
        }
    }

    void SpawnSatellitesInFrontCircle()
    {
        Transform cam = Camera.main.transform;
        Vector3 center = cam.position + cam.forward * forwardOffset;

        for (int i = 0; i < satelliteCount; i++)
        {
            float angle = i * Mathf.PI * 2f / satelliteCount;
            float x = Mathf.Cos(angle) * radius;
            float z = Mathf.Sin(angle) * radius;
            float y = Random.Range(-heightRange, heightRange);

            Vector3 offset = new Vector3(x, y, z);
            Vector3 position = center + offset;

            var anchor = new GameObject("MenuSatellite").transform;
            anchor.SetPositionAndRotation(position, Quaternion.identity);
            anchor.LookAt(cam.position);

            satellites.Add(anchor.gameObject);
            rotationAxes.Add(Random.onUnitSphere);
            _ = ModelLibrary.Instantiate(satelliteModelFiles[Random.Range(0, satelliteModelFiles.Length)], anchor);
        }
    }
}
