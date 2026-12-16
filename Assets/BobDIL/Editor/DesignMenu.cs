using UnityEditor;

namespace BobDIL.Editor
{
    // Persist the request across the domain reload when leaving Play mode.
    [InitializeOnLoad]
    public static class DesignMenu
    {
        const string Pending="BobDIL.OpenFrameDesigner";
        static DesignMenu()
        {
            EditorApplication.playModeStateChanged+=state => {
                if(state==PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall+=OpenPending;
            };
            EditorApplication.delayCall+=OpenPending;
        }
        [MenuItem("BobDIL/Design/Frame")]
        public static void OpenFrame()
        {
            SessionState.SetBool(Pending,true);
            if(EditorApplication.isPlayingOrWillChangePlaymode) EditorApplication.isPlaying=false;
            else OpenPending();
        }
        static void OpenPending()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode || !SessionState.GetBool(Pending,false)) return;
            SessionState.SetBool(Pending,false); FrameEditor.Open();
        }
    }
}
