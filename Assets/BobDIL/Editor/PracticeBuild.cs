using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using BobDIL;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.Build.Reporting;

public static class PracticeBuild
{
    public static void Run()
    {
        var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes = new[] { "Assets/BobDIL/Practice.unity" },
            locationPathName = "build/practice-player/BobDIL.x86_64",
            target = BuildTarget.StandaloneLinux64,
            options = BuildOptions.None
        });
        if (result.summary.result != BuildResult.Succeeded)
            throw new InvalidOperationException("Failed to build BobDIL player");
    }
}
#endif
