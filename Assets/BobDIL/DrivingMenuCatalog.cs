using UnityEngine;

namespace BobDIL
{
    // Asset references keep the menu's configured vehicles and imported courses in player builds.
    public sealed class DrivingMenuCatalog : ScriptableObject
    {
        public DrivingModelProvider[] models=new DrivingModelProvider[0];
        public TextAsset[] courses=new TextAsset[0];
    }
}
