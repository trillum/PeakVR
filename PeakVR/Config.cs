using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using BepInEx;
using BepInEx.Configuration;

namespace PeakVR;



public static class ModConfig
{
    public enum VrApi
    {
        [Description("OpenVR")]
        OpenVr,
        [Description("OpenXR")]
        OpenXr
    }
    
    public static ConfigEntry<VrApi> PreferredVrApi;
    public static ConfigEntry<bool> ShowDebugInfo;
    
    
    private static ConfigFile configFile;
    private static bool initialized = false;
    
    public static void Init()
    {
        if (initialized) return;
        initialized = true;
        
        configFile = new ConfigFile(Path.Combine(Paths.ConfigPath, "peakvr.cfg"), true);

        // Process.GetCurrentProcess().Exited += ((sender, args) =>
        // {
        //    configFile.Save(); 
        // });
        
        BindConfig();
    }

    private static void BindConfig()
    {
        PreferredVrApi = configFile.Bind("VR",    
            "PreferredVrApi", 
            VrApi.OpenXr, 
            "The preferred VR API to use."); 

        ShowDebugInfo = configFile.Bind("Debug", 
            "ShowDebugInfo",
            false,
            "Whether or not to show debug information from VR peripherals.");
    }
}