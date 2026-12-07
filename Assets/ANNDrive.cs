using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

public class ANNDrive : MonoBehaviour
{
    public float visibleDistance = 50f, speed = 25f, rotationSpeed = 100f;
    public TerrainCollider terrain;
    public int epochs = 500, seed = 42;
    public bool loadFromFile = false, driveAfterTraining = false;
    public float translation, rotation;
    ANN ann;
    bool trainingDone;
    float trainingProgress;
    double lastMSE = double.NaN;
    string status = "Waiting";
    class Sample { public List<double> x, y; }
    string Header => KartSensors.Contract(visibleDistance, speed, rotationSpeed);
    void Start()
    {
        if (terrain == null) terrain = FindFirstObjectByType<TerrainCollider>();
        if (!KartSensors.ValidSettings(terrain, visibleDistance, speed, rotationSpeed))
        { Fail("Missing terrain or invalid settings"); return; }
        var previousRandom = UnityEngine.Random.state;
        UnityEngine.Random.InitState(seed);
        ann = new ANN(5, 2, 1, 10, 0.1);
        UnityEngine.Random.state = previousRandom;
        if (loadFromFile)
        {
            try
            {
                var lines = File.ReadAllLines(KartSensors.WeightsPath);
                if (lines.Length != 2 || lines[0] != Header) throw new InvalidDataException("Incompatible weights/settings");
                ann.LoadWeights(lines[1]);
                trainingProgress = 1; trainingDone = true; status = "Inference (loaded weights)";
            }
            catch (Exception e) { Fail(e.Message); }
        }
        else StartCoroutine(LoadTrainingSet());
    }
    void Fail(string message)
    { trainingDone = false; status = "ERROR: " + message; Debug.LogError(status, this); }
    List<Sample> ReadSamples()
    {
        var rows = new List<Sample>();
        using (var reader = File.OpenText(KartSensors.DataPath))
        {
            if (reader.ReadLine() != Header) throw new InvalidDataException("Incompatible dataset/settings");
            string line; int number = 1;
            while ((line = reader.ReadLine()) != null)
            {
                number++;
                if (string.IsNullOrWhiteSpace(line)) continue;
                var fields = line.Split(',');
                if (fields.Length != 7) throw new InvalidDataException("Invalid row " + number);
                var v = new double[7];
                for (int i = 0; i < 7; i++)
                    if (!double.TryParse(fields[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v[i]) ||
                        double.IsNaN(v[i]) || double.IsInfinity(v[i]) || v[i] > 1 || v[i] < (i < 5 ? 0 : -1))
                        throw new InvalidDataException("Invalid value at row " + number);
                if (v[5] == 0 && v[6] == 0) continue;
                rows.Add(new Sample { x = new List<double> { v[0], v[1], v[2], v[3], v[4] },
                    y = new List<double> { v[5], v[6] } }); // tanh already outputs [-1,1]
            }
        }
        if (rows.Count == 0) throw new InvalidDataException("No usable training samples");
        int straight = 0, left = 0, right = 0;
        foreach (Sample row in rows) { if (row.y[0] > 0 && row.y[1] == 0) straight++; if (row.y[1] < 0) left++; if (row.y[1] > 0) right++; }
        Debug.Log($"Rows={rows.Count}; straight={straight}; left={left}; right={right}", this);
        if (straight == 0 || left == 0 || right == 0) Debug.LogWarning("Dataset lacks straight/left/right coverage", this);
        return rows;
    }
    IEnumerator LoadTrainingSet()
    {
        List<Sample> rows = null; string error = null;
        try { if (epochs < 1) throw new ArgumentException("Epochs must be positive"); rows = ReadSamples(); }
        catch (Exception e) { error = e.Message; }
        if (error != null) { Fail(error); yield break; }
        var rng = new System.Random(seed);
        int[] order = new int[rows.Count]; for (int i = 0; i < order.Length; i++) order[i] = i;
        string best = ann.PrintWeights(); double bestMSE = double.PositiveInfinity;
        status = "Training";
        for (int epoch = 0; epoch < epochs; epoch++)
        {
            for (int i = order.Length - 1; i > 0; i--) { int j = rng.Next(i + 1); int tmp = order[i]; order[i] = order[j]; order[j] = tmp; }
            for (int i = 0; i < order.Length; i++)
            {
                Sample row = rows[order[i]]; ann.Train(row.x, row.y);
                if ((i + 1) % 512 == 0) yield return null;
            }
            // Evaluate the SAME fixed candidate weights after the epoch, without training.
            double sum = 0;
            for (int i = 0; i < rows.Count; i++)
            {
                Sample row = rows[i]; var prediction = ann.CalcOutput(row.x);
                for (int j = 0; j < 2; j++) { double d = row.y[j] - prediction[j]; sum += d * d; }
                if ((i + 1) % 512 == 0) yield return null;
            }
            double mse = sum / (2.0 * rows.Count);
            if (!double.IsNaN(mse) && !double.IsInfinity(mse) && mse < bestMSE)
            { bestMSE = mse; best = ann.PrintWeights(); ann.alpha = Math.Min(0.2, ann.alpha * 1.01); }
            else { ann.LoadWeights(best); ann.alpha = Math.Max(0.001, ann.alpha * 0.5); }
            lastMSE = bestMSE; trainingProgress = (epoch + 1f) / epochs;
            yield return null;
        }
        if (double.IsInfinity(bestMSE)) { Fail("No finite training result"); yield break; }
        try
        {
            ann.LoadWeights(best);
            Directory.CreateDirectory(KartSensors.DataDirectory);
            File.WriteAllLines(KartSensors.WeightsPath, new[] { Header, best });
            status = driveAfterTraining ? "Inference (trained)" : "Saved; stop Play and enable Load From File";
            trainingDone = driveAfterTraining;
            Debug.Log("Saved weights: " + KartSensors.WeightsPath, this);
        }
        catch (Exception e) { Fail(e.Message); }
    }
    void FixedUpdate()
    {
        if (!trainingDone) return;
        var inputs = KartSensors.Read(transform, terrain, visibleDistance);
        var outputs = ann.CalcOutput(inputs);
        if (outputs.Exists(v => double.IsNaN(v) || double.IsInfinity(v))) { Fail("Invalid prediction"); return; }
        float throttle = Mathf.Clamp((float)outputs[0], -1, 1);
        float steer = Mathf.Clamp((float)outputs[1], -1, 1);
        translation = throttle * speed * Time.fixedDeltaTime;
        rotation = steer * rotationSpeed * Time.fixedDeltaTime;
        KartSensors.Move(transform, throttle, steer, speed, rotationSpeed);
    }
    void OnGUI()
    {
        GUI.Label(new Rect(20, 20, 900, 25), status);
        GUI.Label(new Rect(20, 45, 500, 25), $"Training MSE: {lastMSE:F6} | alpha: {ann?.alpha:F4} | {trainingProgress:P0}");
        GUI.Label(new Rect(20, 70, 500, 25), $"Step movement: {translation:F3} | yaw: {rotation:F3}");
    }
}