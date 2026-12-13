using System;
using UdonSharpEditor;
using System.Text;
using UnityEditor;
using UnityEngine;
using VRC.SDKBase;

[CustomEditor(typeof(PaginatedRanksHandler))]
public class PaginatedRanksHandlerEditor : Editor
{
    private const string PrefServerBase = "BuggyPyramid.PaginatedRanks.ServerBase";

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        EditorGUILayout.Space(12);
        EditorGUILayout.HelpBox("URLs use a placeholder. The local scoreboard key is added at build time.", MessageType.Info);
        EditorGUILayout.LabelField("URL Generator", EditorStyles.boldLabel);

        string serverBase = EditorPrefs.GetString(PrefServerBase, "http://localhost:8080");

        serverBase = EditorGUILayout.TextField("Server Base", serverBase);

        EditorPrefs.SetString(PrefServerBase, serverBase);

        bool disabled = string.IsNullOrWhiteSpace(serverBase);
        using (new EditorGUI.DisabledScope(disabled))
        {
            if (GUILayout.Button("Generate 100 Page URLs"))
            {
                GenerateUrls((PaginatedRanksHandler)target, serverBase, AztecScoreboardBuild.Placeholder);
            }
        }
    }

    private static void GenerateUrls(PaginatedRanksHandler handler, string serverBase, string clientKey)
    {
        if (handler == null) return;

        string baseTrimmed = (serverBase ?? string.Empty).Trim();
        if (baseTrimmed.EndsWith("/")) baseTrimmed = baseTrimmed.TrimEnd('/');

        Undo.RecordObject(handler, "Generate Page URLs");

        VRCUrl[] addresses = new VRCUrl[100];

        for (int page = 0; page < 100; page++)
        {
            string json = "{\"clientkey\":\"" + EscapeJson(clientKey) + "\",\"page\":" + page + "}";
            string b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(json));
            string fullUrl = baseTrimmed + "/data/page/" + b64;

            addresses[page] = new VRCUrl(fullUrl);
        }
        handler.pageUrls = addresses;
        UdonSharpEditorUtility.CopyProxyToUdon(handler);
        EditorUtility.SetDirty(handler);
        Debug.Log("[PaginatedRanksHandlerEditor] Generated 100 page URLs on " + handler.name);
    }

    private static string EscapeJson(string value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        return value.Replace("\\", "\\\\").Replace("\"", "\\\"");
    }
}
