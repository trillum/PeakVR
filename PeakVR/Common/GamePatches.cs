using System;
using PeakVR.Game;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;

namespace PeakVR.Common
{
    public class GamePatches : MonoBehaviour
    {
        private void Awake()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            Application.onBeforeRender += OnBeforeRenderUpdate;
        }

        private void Start()
        {
            
        }

        private void Update()
        {
            throw new NotImplementedException();
        }

        private void OnBeforeRenderUpdate()
        {
            
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Single)
            {
                new GameObject("VRCamera").AddComponent<HmdCamera>();
                new GameObject("VRControllerL").AddComponent<LeftController>();
                new GameObject("VRControllerR").AddComponent<RightController>();
            }
        }
    }
}