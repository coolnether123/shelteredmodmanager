using UnityEngine;
namespace ShelteredAPI.Scenarios.Infrastructure.Unity{
    internal sealed class ScenarioSceneSpritePlacementRoot
    {
        private const string RuntimeRootName = "ShelteredAPI.SceneSpritePlacements";
        private GameObject _runtimeRoot;
        private bool _checkedForStaleRoots;

        public GameObject CreateFresh()
        {
            _runtimeRoot = new GameObject(RuntimeRootName);
            return _runtimeRoot;
        }

        public void Clear()
        {
            if (_runtimeRoot != null)
                Object.Destroy(_runtimeRoot);
            _runtimeRoot = null;

            // Recover roots left by an earlier runtime instance. Subsequent clears
            // run from the quest update and can use the root this instance owns.
            if (_checkedForStaleRoots)
                return;

            DestroyNamedRoots();
            _checkedForStaleRoots = true;
        }

        private static void DestroyNamedRoots()
        {
            GameObject[] objects = Object.FindObjectsOfType<GameObject>();
            for (int i = 0; objects != null && i < objects.Length; i++)
            {
                GameObject candidate = objects[i];
                if (candidate != null && candidate.name == RuntimeRootName)
                    Object.Destroy(candidate);
            }
        }
    }
}
