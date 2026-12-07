using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

public class Drive : MonoBehaviour
{
    public float speed = 25f;
    public float rotationSpeed = 100f;
    public float visibleDistance = 50f;
    public TerrainCollider terrain;
    public bool recordTrainingData = true;
    public float translationInput, rotationInput;
    StreamWriter writer;
    int samples;
    bool ready;
    void OnEnable()
    {
        if (terrain == null) terrain = FindFirstObjectByType<TerrainCollider>();
        if (!KartSensors.ValidSettings(terrain, visibleDistance, speed, rotationSpeed))
        { Debug.LogError("Missing terrain or invalid driving settings", this); enabled = false; return; }
        try
        {
            if (recordTrainingData)
            {
                Directory.CreateDirectory(KartSensors.DataDirectory);
                string path = KartSensors.DataPath;
                string header = KartSensors.Contract(visibleDistance, speed, rotationSpeed);
                bool existing = File.Exists(path) && new FileInfo(path).Length > 0;
                if (existing && File.ReadLines(path).First() != header)
                    throw new InvalidDataException("Dataset settings differ. Archive the old v2 CSV first.");
                writer = new StreamWriter(path, true);
                writer.AutoFlush = true;
                if (!existing) writer.WriteLine(header);
                Debug.Log("Recording: " + path, this);
            }
            ready = true;
        }
        catch (Exception e) { Debug.LogError(e.Message, this); enabled = false; }
    }
    void Update()
    {
        Keyboard k = Keyboard.current;
        translationInput = k == null ? 0 :
            ((k.wKey.isPressed || k.upArrowKey.isPressed) ? 1 : 0) -
            ((k.sKey.isPressed || k.downArrowKey.isPressed) ? 1 : 0);
        rotationInput = k == null ? 0 :
            ((k.dKey.isPressed || k.rightArrowKey.isPressed) ? 1 : 0) -
            ((k.aKey.isPressed || k.leftArrowKey.isPressed) ? 1 : 0);
    }
    void FixedUpdate()
    {
        if (!ready) return;
        // Read before applying the action; retain straight driving (steer == 0).
        var inputs = KartSensors.Read(transform, terrain, visibleDistance);
        if (writer != null && (translationInput != 0 || rotationInput != 0))
        {
            try
            {
                writer.WriteLine(string.Join(",", inputs.Select(KartSensors.Format)) + "," +
                    KartSensors.Format(translationInput) + "," + KartSensors.Format(rotationInput));
                samples++;
            }
            catch (Exception e) { Debug.LogError(e.Message, this); enabled = false; return; }
        }
        KartSensors.Move(transform, translationInput, rotationInput, speed, rotationSpeed);
    }
    void OnDisable()
    {
        ready = false;
        if (writer != null) { writer.Dispose(); writer = null; Debug.Log("Recorded rows: " + samples, this); }
    }
    void OnApplicationFocus(bool focused)
    { if (!focused) { translationInput = 0; rotationInput = 0; } }
    void OnGUI() => GUI.Label(new Rect(20, 20, 450, 28), "Manual drive | recorded rows: " + samples);
}