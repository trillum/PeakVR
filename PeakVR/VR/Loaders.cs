using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine.XR.OpenXR.Features;
using Unity.XR.OpenVR;
using UnityEngine;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;

namespace PeakVR.XR;

public class Loaders
{
    public class XrPluginOpenVrToggler : XrPluginToggler
    {
        protected override XRLoader CreateLoader()
        {
            OpenVRLoader openVRLoader = ScriptableObject.CreateInstance<OpenVRLoader>();
            OpenVRSettings settings = OpenVRSettings.GetSettings();
            if (settings == null)
            {
                throw new Exception("OpenVRSettings instance is null");
            }

            settings.EditorAppKey = "uuvr";
            settings.InitializationType = OpenVRSettings.InitializationTypes.Scene;
            settings.StereoRenderingMode = OpenVRSettings.StereoRenderingModes.MultiPass;
            settings.ActionManifestFileRelativeFilePath = Path.Combine("StreamingAssets", OpenVRSettings.StreamingAssetsFolderName, "actions.json");
            settings.MirrorView = OpenVRSettings.MirrorViewModes.Right;
            return openVRLoader;
        }
    }

    public class XrPluginOpenXrToggler : XrPluginToggler
    {
        private static readonly string[] InteractionProfileTypeNames =
        {
            "UnityEngine.XR.OpenXR.Features.Interactions.OculusTouchControllerProfile",
            "UnityEngine.XR.OpenXR.Features.Interactions.ValveIndexControllerProfile",
            "UnityEngine.XR.OpenXR.Features.Interactions.HTCViveControllerProfile",
            "UnityEngine.XR.OpenXR.Features.Interactions.MicrosoftMotionControllerProfile",
            "UnityEngine.XR.OpenXR.Features.Interactions.KHRSimpleControllerProfile"
        };

        protected override XRLoader CreateLoader()
        {
            ConfigureOpenXrSettings();
            OpenXRLoader result = ScriptableObject.CreateInstance<OpenXRLoader>();
            return result;
        }

        private static void ConfigureOpenXrSettings()
        {
            OpenXRSettings settings = OpenXRSettings.Instance;
            settings.renderMode = OpenXRSettings.RenderMode.MultiPass;

            FieldInfo featuresField = typeof(OpenXRSettings).GetField("features", BindingFlags.Instance | BindingFlags.NonPublic);
            if (featuresField == null)
            {
                throw new MissingFieldException(typeof(OpenXRSettings).FullName, "features");
            }

            var configuredFeatures = new List<OpenXRFeature>();
            if (featuresField.GetValue(settings) is OpenXRFeature[] existingFeatures)
            {
                foreach (OpenXRFeature feature in existingFeatures)
                {
                    if (feature != null && !configuredFeatures.Exists(candidate => candidate.GetType() == feature.GetType()))
                    {
                        configuredFeatures.Add(feature);
                    }
                }
            }

            int addedProfiles = 0;
            foreach (string typeName in InteractionProfileTypeNames)
            {
                Type profileType = FindFeatureType(typeName);
                if (profileType == null)
                {
                    Debug.LogWarning($"OpenXR interaction profile type not found: {typeName}");
                    continue;
                }

                OpenXRFeature feature = configuredFeatures.Find(candidate => candidate.GetType() == profileType);
                if (feature == null)
                {
                    feature = ScriptableObject.CreateInstance(profileType) as OpenXRFeature;
                    if (feature == null)
                    {
                        Debug.LogWarning($"Failed to instantiate OpenXR interaction profile: {typeName}");
                        continue;
                    }

                    feature.hideFlags = HideFlags.DontSave;
                    configuredFeatures.Add(feature);
                }

                feature.enabled = true;
                addedProfiles++;
            }

            if (addedProfiles == 0)
            {
                Debug.LogWarning("No OpenXR interaction profiles were configured. Controller input is unlikely to work.");
            }

            featuresField.SetValue(settings, configuredFeatures.ToArray());
        }

        private static Type FindFeatureType(string fullTypeName)
        {
            Assembly assembly = typeof(OpenXRSettings).Assembly;
            Type featureType = assembly.GetType(fullTypeName, throwOnError: false);
            if (featureType != null)
            {
                return featureType;
            }

            string shortName = fullTypeName[(fullTypeName.LastIndexOf('.') + 1)..];
            foreach (Type candidate in assembly.GetTypes())
            {
                if (candidate.Name == shortName && typeof(OpenXRFeature).IsAssignableFrom(candidate))
                {
                    return candidate;
                }
            }

            return null;
        }
    }

    public abstract class XrPluginToggler : VrToggler
    {
        protected XRGeneralSettings _generalSettings;

        protected XRManagerSettings _managerSetings;

        protected override bool SetUp()
        {
            _generalSettings = ScriptableObject.CreateInstance<XRGeneralSettings>();
            _managerSetings = ScriptableObject.CreateInstance<XRManagerSettings>();
            _generalSettings.Manager = _managerSetings;
            _managerSetings.loaders.Add(CreateLoader());
            _managerSetings.InitializeLoaderSync();
            if (_managerSetings.activeLoader == null)
            {
                throw new Exception($"Cannot initialize {ModConfig.PreferredVrApi.Value} loader. Maybe the VR headset or runtime wasn't ready?");
            }

            return true;
        }

        protected override bool EnableVr()
        {
            _managerSetings.StartSubsystems();
            return _managerSetings.activeLoader != null;
        }

        protected override bool DisableVr()
        {
            _managerSetings.StopSubsystems();
            return true;
        }

        protected abstract XRLoader CreateLoader();
    }

    public abstract class VrToggler
    {
        private bool _isSetUp;

        public bool IsVrEnabled { get; private set; }

        protected abstract bool SetUp();

        protected abstract bool EnableVr();

        protected abstract bool DisableVr();

        public void SetVrEnabled(bool nextVrEnabled)
        {
            if (!_isSetUp)
            {
                _isSetUp = SetUp();
            }

            if (nextVrEnabled)
            {
                IsVrEnabled = EnableVr();
            }
            else if (DisableVr())
            {
                IsVrEnabled = false;
            }
        }
    }

    public class VrTogglerManager
    {
        private VrToggler _toggler;

        public VrTogglerManager()
        {
            SetUpToggler();
            _toggler?.SetVrEnabled(nextVrEnabled: true);
        }

        private void SetUpToggler()
        {
            if (_toggler != null)
            {
                _toggler.SetVrEnabled(nextVrEnabled: false);
            }

            switch (ModConfig.PreferredVrApi.Value)
            {
                case ModConfig.VrApi.OpenVr:
                    _toggler = new XrPluginOpenVrToggler();
                    break;
                case ModConfig.VrApi.OpenXr:
                    _toggler = new XrPluginOpenXrToggler();
                    break;
                default:
                    throw new ArgumentOutOfRangeException();
            }
        }

        public void ToggleVr()
        {
            _toggler.SetVrEnabled(!_toggler.IsVrEnabled);
        }
    }
}
