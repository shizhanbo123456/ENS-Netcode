using System.Collections;
#if UNITY_2017_1_OR_NEWER
using UnityEngine;
#endif

public class ServerLauncher
#if UNITY_2017_1_OR_NEWER
    : MonoBehaviour
#endif
{
    private DedicateServerProgram server;
    private void Awake()
    {
        server = new();
        server.Start();
    }
    private void Update()
    {
        server.Loop();
    }
}
