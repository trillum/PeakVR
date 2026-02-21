using System;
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
            openVRLoader.Initialize();
            OpenVRSettings settings = OpenVRSettings.GetSettings();
            if (settings == null)
            {
                throw new Exception("OpenVRSettings instance is null");
            }

            settings.EditorAppKey = "uuvr";
            settings.InitializationType = OpenVRSettings.InitializationTypes.Scene;
            settings.StereoRenderingMode = OpenVRSettings.StereoRenderingModes.MultiPass;
            settings.SetMirrorViewMode(OpenVRSettings.MirrorViewModes.Right);
            return openVRLoader;
        }
    }

    public class XrPluginOpenXrToggler : XrPluginToggler
    {
        protected override XRLoader CreateLoader()
        {
            OpenXRLoader result = ScriptableObject.CreateInstance<OpenXRLoader>();
            OpenXRSettings.Instance.renderMode = OpenXRSettings.RenderMode.MultiPass;
            return result;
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
                throw new Exception("Cannot initialize OpenXR Loader. Maybe The VR headset wasn't ready?");
            }

            return true;
        }

        protected override bool EnableVr()
        {
            _managerSetings.StartSubsystems();
            bool flag = _managerSetings.activeLoader.Initialize();
            bool flag2 = _managerSetings.activeLoader.Start();
            return flag && flag2;
        }

        protected override bool DisableVr()
        {
            bool flag = _managerSetings.activeLoader.Stop();
            bool flag2 = _managerSetings.activeLoader.Deinitialize();
            return flag && flag2;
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