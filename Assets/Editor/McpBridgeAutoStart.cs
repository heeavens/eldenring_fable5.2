using System;
using UnityEditor;
using UnityEngine;

// Starts the MCP for Unity stdio bridge after every domain reload so tooling can reconnect unattended.
[InitializeOnLoad]
public static class McpBridgeAutoStart
{
    static McpBridgeAutoStart()
    {
        EditorApplication.delayCall += Start;
    }

    static void Start()
    {
        try
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                var type = asm.GetType("MCPForUnity.Editor.McpCiBoot");
                if (type == null) continue;
                type.GetMethod("StartStdioForCi")?.Invoke(null, null);
                return;
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("MCP bridge auto-start failed: " + e.Message);
        }
    }
}
