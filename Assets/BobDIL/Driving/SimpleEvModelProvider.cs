using UnityEngine;

namespace BobDIL
{
    [CreateAssetMenu(menuName="BobDIL/Placeholder EV Model")]
    public sealed class SimpleEvModelProvider : DrivingModelProvider
    {
        public override string DisplayName => "Placeholder EV";
        public override IDrivingModel Create(DrivingModelSetup setup) => new SimpleEvModel(setup.wheelbase);
    }
}
