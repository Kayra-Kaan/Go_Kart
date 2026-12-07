using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

// One sensor/actuator contract shared by manual driving and inference.
public static class KartSensors
{
    public static string DataDirectory => Application.isEditor
        ? Path.GetFullPath(Path.Combine(Application.dataPath, "..", "TrainingData"))
        : Path.Combine(Application.persistentDataPath, "TrainingData");
    public static string DataPath => Path.Combine(DataDirectory, "trainingData_v2.csv");
    public static string WeightsPath => Path.Combine(DataDirectory, "weights_v2.txt");
    public static string Format(double v) => v.ToString("R", CultureInfo.InvariantCulture);
    public static string Contract(float range, float speed, float rotationSpeed) =>
        "# kart-v2;tanh;F,R,L,FR,FL;range=" + Format(range) + ";speed=" + Format(speed) +
        ";rotation=" + Format(rotationSpeed) + ";dt=" + Format(Time.fixedDeltaTime);
    public static List<double> Read(Transform kart, TerrainCollider terrain, float range)
    {
        Vector3 f = kart.forward, r = kart.right;
        Vector3[] dirs = { f, r, -r, (f + r).normalized, (f - r).normalized };
        var inputs = new List<double>(5);
        foreach (Vector3 direction in dirs)
        {
            // Only the original track terrain; ignore other karts and the ground plane.
            bool found = terrain.Raycast(new Ray(kart.position, direction), out RaycastHit hit, range);
            inputs.Add(found ? 1.0 - Mathf.Clamp01(hit.distance / range) : 0.0);
            Debug.DrawRay(kart.position, direction * (found ? hit.distance : range),
                found ? Color.green : Color.red, Time.fixedDeltaTime);
        }
        return inputs;
    }
    public static void Move(Transform kart, float throttle, float steer, float speed, float rotationSpeed)
    {
        kart.Translate(0, 0, throttle * speed * Time.fixedDeltaTime);
        kart.Rotate(0, steer * rotationSpeed * Time.fixedDeltaTime, 0);
    }
    public static bool ValidSettings(TerrainCollider terrain, float range, float speed, float turn) =>
        terrain != null && range > 0 && speed > 0 && turn > 0 &&
        !float.IsInfinity(range) && !float.IsInfinity(speed) && !float.IsInfinity(turn);
}