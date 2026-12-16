using System;
using System.Diagnostics;
using System.IO;
using UnityEngine;

namespace BobDIL
{
    public sealed class BobDilDemo : MonoBehaviour
    {
        public double stepSeconds = 0.002;
        public int maxStepsPerFrame = 4;
        public double frameBudgetMilliseconds = 5;
        FmuSession fmu;
        uint[] inputRefs, outputRefs;
        readonly double[] inputs = new double[3];
        readonly double[] outputs = new double[15];
        readonly Stopwatch stepWatch = new Stopwatch();
        public Transform vehicle;
        public Camera view;
        public VehicleOrbitCamera cameraRig;
        string status = "Ready. Start loads the staged vehicle FMU.";
        bool running;
        double accumulator, simulated, wallStarted, lag, lastStepMilliseconds;
        float steering, throttle, brake;
        Vector3 previousPosition, currentPosition;
        Quaternion previousRotation, currentRotation;

        void Awake()
        {
            Application.targetFrameRate = 60;
            if (vehicle == null || view == null)
            {
                UnityEngine.Debug.LogError("Open Assets/BobDIL/Starter.unity: the vehicle and camera must be assigned.");
                enabled = false;
                return;
            }
            if (cameraRig == null) cameraRig = view.GetComponent<VehicleOrbitCamera>();
            if (cameraRig == null) cameraRig = view.gameObject.AddComponent<VehicleOrbitCamera>();
            cameraRig.target = vehicle;
            cameraRig.Apply();
        }

        void StartSimulation()
        {
            StopSimulation();
            try
            {
                if (stepSeconds <= 0 || double.IsNaN(stepSeconds) || double.IsInfinity(stepSeconds) ||
                    maxStepsPerFrame < 1 || frameBudgetMilliseconds <= 0)
                    throw new ArgumentException("Step size, step limit, and frame budget must be positive.");
                fmu = new FmuSession(Path.Combine(Application.streamingAssetsPath, "VehicleFMU"));
                inputRefs = new[] { fmu.ResolveReal("steeringAngleCommand", true),
                    fmu.ResolveReal("acceleratorPedalCommand", true), fmu.ResolveReal("brakePedalCommand", true) };
                string[] names = { "vehicleSpeed", "velX", "velY", "yawVel", "roll", "handwheelTorque",
                    "chassis.chassisFrame.r_0[1]", "chassis.chassisFrame.r_0[2]", "chassis.chassisFrame.r_0[3]",
                    "chassis.chassisFrame.R.T[1,1]", "chassis.chassisFrame.R.T[1,2]", "chassis.chassisFrame.R.T[1,3]",
                    "chassis.chassisFrame.R.T[3,1]", "chassis.chassisFrame.R.T[3,2]", "chassis.chassisFrame.R.T[3,3]" };
                outputRefs = new uint[names.Length];
                for (int i = 0; i < names.Length; ++i) outputRefs[i] = fmu.ResolveReal(names[i]);
                steering = throttle = brake = 0;
                Array.Clear(inputs, 0, inputs.Length);
                fmu.SetReal(inputRefs, inputs);
                fmu.Initialize();
                var visuals = vehicle.GetComponent<VehicleVisuals>();
                if (visuals != null)
                {
                    var reference = new double[3];
                    fmu.GetReal(new[] { fmu.ResolveReal("chassis.chassisReferencePosition[1]"),
                        fmu.ResolveReal("chassis.chassisReferencePosition[2]"),
                        fmu.ResolveReal("chassis.chassisReferencePosition[3]") }, reference);
                    foreach (double value in reference)
                        if (double.IsNaN(value) || double.IsInfinity(value)) throw new InvalidOperationException("Invalid FMU chassis reference position.");
                    visuals.SetOrigin(ToUnity(reference[0],reference[1],reference[2]));
                }
                ReadPose();
                previousPosition = currentPosition;
                previousRotation = currentRotation;
                vehicle.SetPositionAndRotation(currentPosition, currentRotation);
                accumulator = simulated = lag = lastStepMilliseconds = 0;
                wallStarted = Time.realtimeSinceStartupAsDouble;
                running = true;
                status = "Running";
            }
            catch (Exception error) { Fail(error); }
        }

        void Update()
        {
            if (!running) return;
            try
            {
                // Keyboard controls; sliders below also work when keys are released.
                if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.D))
                    steering = Input.GetKey(KeyCode.A) ? 0.5f : -0.5f;
                if (Input.GetKeyUp(KeyCode.A) || Input.GetKeyUp(KeyCode.D)) steering = 0;
                if (Input.GetKey(KeyCode.W)) throttle = 0.2f;
                if (Input.GetKeyUp(KeyCode.W)) throttle = 0;
                if (Input.GetKey(KeyCode.S)) brake = 0.5f;
                if (Input.GetKeyUp(KeyCode.S)) brake = 0;
                inputs[0] = steering; inputs[1] = throttle; inputs[2] = brake;
                // Limit catch-up work. The model clock advances only after a successful step.
                accumulator = Math.Min(accumulator + Time.unscaledDeltaTime, stepSeconds * maxStepsPerFrame);
                stepWatch.Restart();
                for (int i = 0; accumulator >= stepSeconds && i < maxStepsPerFrame; ++i)
                {
                    fmu.SetReal(inputRefs, inputs);
                    double before = stepWatch.Elapsed.TotalMilliseconds;
                    fmu.Step(stepSeconds);
                    lastStepMilliseconds = stepWatch.Elapsed.TotalMilliseconds - before;
                    simulated = fmu.Time;
                    accumulator = Math.Max(0, accumulator - stepSeconds);
                    previousPosition = currentPosition;
                    previousRotation = currentRotation;
                    ReadPose();
                    if (stepWatch.Elapsed.TotalMilliseconds >= frameBudgetMilliseconds) break;
                }
                lag = Math.Max(0, Time.realtimeSinceStartupAsDouble - wallStarted - simulated);
                float alpha = Mathf.Clamp01((float)(accumulator / stepSeconds));
                vehicle.SetPositionAndRotation(Vector3.Lerp(previousPosition, currentPosition, alpha),
                    Quaternion.Slerp(previousRotation, currentRotation, alpha));
            }
            catch (Exception error) { Fail(error); }
        }

        // Modelica: x forward, y left, z up. Unity: x right, y up, z forward.
        static Vector3 ToUnity(double x, double y, double z) => new Vector3((float)-y, (float)z, (float)x);
        void ReadPose()
        {
            fmu.GetReal(outputRefs, outputs);
            foreach (double value in outputs)
                if (double.IsNaN(value) || double.IsInfinity(value)) throw new InvalidOperationException("FMU returned non-finite telemetry.");
            currentPosition = ToUnity(outputs[6], outputs[7], outputs[8]);
            // Rows of Modelica's world-to-body matrix are body axes resolved in world coordinates.
            currentRotation = Quaternion.LookRotation(ToUnity(outputs[9], outputs[10], outputs[11]),
                ToUnity(outputs[12], outputs[13], outputs[14]));
        }
        void OnGUI()
        {
            Matrix4x4 oldMatrix = GUI.matrix;
            float scale = Mathf.Max(1,Screen.height/850f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale,scale,1));
            GUILayout.BeginArea(new Rect(16, 16, 310, 510), GUI.skin.box);
            GUILayout.Label("BobDIL | Unity + FMI 2.0 Co-Simulation");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("3/4")) cameraRig?.SetView(0);
            if (GUILayout.Button("Side")) cameraRig?.SetView(1);
            if (GUILayout.Button("Top")) cameraRig?.SetView(2);
            GUILayout.EndHorizontal();
            GUILayout.Label("Right-drag to orbit · Scroll to zoom");
            var visuals = vehicle != null ? vehicle.GetComponent<VehicleVisuals>() : null;
            if (visuals != null && visuals.Frame != null)
            {
                var frame = visuals.Frame;
                GUILayout.Label(frame.name);
                GUILayout.Label(frame.kind == "spaceframe" ? $"Spaceframe · {frame.tubes.Count} tubes" : $"Monocoque · {frame.panels.Count} panels");
                if ((frame.kind == "spaceframe" ? frame.tubes.Count : frame.panels.Count) == 0)
                    GUILayout.Label("Chassis not defined. Use BobDIL → Frame Editor.");
                GUILayout.Label("Suspension shown at configured nominal position.");
            }
            GUILayout.Label(status);
            if (GUILayout.Button(running ? "Stop" : "Start / Restart"))
            {
                if (running) { StopSimulation(); status = "Stopped"; }
                else StartSimulation();
            }
            GUILayout.Label($"Simulation {simulated:F3} s   |   Lag {lag:F3} s");
            GUILayout.Label($"Last step {lastStepMilliseconds:F2} ms   |   Budget {stepSeconds * 1000:F2} ms");
            if (lag > 0.1) GUILayout.Label("FMU is running slower than wall time.");
            GUILayout.Label($"Speed {outputs[0]:F2} m/s   |   Handwheel torque {outputs[5]:F2} N m");
            GUILayout.Label($"Steering {steering:F2} rad (A / D)");
            steering = GUILayout.HorizontalSlider(steering, -0.5f, 0.5f);
            GUILayout.Label($"Accelerator {throttle:F2} (W)");
            throttle = GUILayout.HorizontalSlider(throttle, 0, 1);
            GUILayout.Label($"Brake {brake:F2} (S)");
            brake = GUILayout.HorizontalSlider(brake, 0, 1);
            if (GUILayout.Button("Release controls")) steering = throttle = brake = 0;
            GUILayout.EndArea();
            GUI.matrix = oldMatrix;
        }
        void Fail(Exception error)
        {
            StopSimulation();
            status = error.Message;
            UnityEngine.Debug.LogException(error);
        }
        void StopSimulation() { running = false; fmu?.Dispose(); fmu = null; }
        void OnDisable() { StopSimulation(); }
        void OnApplicationQuit() { StopSimulation(); }
    }
}
