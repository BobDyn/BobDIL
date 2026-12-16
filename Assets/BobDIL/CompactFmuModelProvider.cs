using System.IO;
using UnityEngine;

namespace BobDIL
{
    [CreateAssetMenu(menuName="BobDIL/Compact DIL FMU Model")]
    public sealed class CompactFmuModelProvider : DrivingModelProvider
    {
        public string streamingAssetsDirectory="CompactDIL";
        public FmuVehicleLayout layout=FmuVehicleLayout.CompactDIL;
        [Range(.05f,1)] public float maximumHandwheelRadians=.5f;
        [System.NonSerialized] public SavedVehicle saved;
        public override string DisplayName => saved!=null ? saved.label :
            layout==FmuVehicleLayout.LiteDIL ? "Lite DIL · Clutch LSD" : "Compact DIL FMU";
        public override bool SupportsReverse => false;
        public override bool SupportsBarriers => false;
        public override bool UseWorkerThread => true;
        public override IDrivingModel Create(DrivingModelSetup setup) =>
            new CompactFmuModel(saved!=null ? saved.directory : Path.Combine(Application.streamingAssetsPath,streamingAssetsDirectory),setup.visualOrigin,maximumHandwheelRadians,layout);
    }
}
