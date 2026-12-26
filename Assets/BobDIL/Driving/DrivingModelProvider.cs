using UnityEngine;

namespace BobDIL
{
    public struct DrivingModelSetup
    {
        public float wheelbase;
        public Vector3 visualOrigin;
        public TextAsset vehicleConfig;
        public double stepSeconds;
    }
    // A provider owns backend configuration and initialization. An FMU provider can
    // own its file/bindings and return an IDrivingModel without changing the driver,
    // cameras, track, timing or HUD. Errors stop the session; no silent fallback.
    public abstract class DrivingModelProvider : ScriptableObject
    {
        public abstract string DisplayName { get; }
        public virtual bool SupportsReverse => true;
        public virtual bool SupportsBarriers => true;
        // Opt in only for models that use no Unity objects/APIs during Reset/Step/Dispose.
        public virtual bool UseWorkerThread => false;
        public abstract IDrivingModel Create(DrivingModelSetup setup);
    }
}
