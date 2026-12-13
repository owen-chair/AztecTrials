using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;
using VRC.SDKBase;
using VRC.Udon;

// UdonSharp proxies can be gone by build time. Only bind the exported
// variables in Unity's transient scene copy, never the source scene.
internal sealed class AztecScoreboardBuild : IProcessSceneWithReport
{
    internal const string Placeholder = "AZTEC_CLIENT_KEY_PLACEHOLDER__";
    const string LocalKey = "UserSettings/AztecTrials.client-key";
    const string Endpoint = "https://aztec.blobfishman.xyz/";

    public int callbackOrder => 100;

    public void OnProcessScene(Scene scene, BuildReport report)
    {
        string key = Environment.GetEnvironmentVariable("AZTECTRIALS_CLIENT_KEY");
        if (string.IsNullOrWhiteSpace(key) && File.Exists(LocalKey))
            key = File.ReadAllText(LocalKey).Trim();
        if (string.IsNullOrWhiteSpace(key)) return;

        foreach (var root in scene.GetRootGameObjects())
        foreach (var udon in root.GetComponentsInChildren<UdonBehaviour>(true))
        {
            var table = udon.publicVariables;
            foreach (string name in table.VariableSymbols.ToArray())
            {
                if (!table.TryGetVariableValue(name, out object value)) continue;
                if (value is VRCUrl url)
                {
                    var bound = Bind(url, key);
                    if (!ReferenceEquals(bound, url) && !table.TrySetVariableValue(name, bound))
                        throw new BuildFailedException("Could not set scoreboard URL on " + udon.name);
                }
                else if (name == "pageUrls" && value is VRCUrl[] pages)
                {
                    var bound = Array.ConvertAll(pages, page => Bind(page, key));
                    if (!table.TrySetVariableValue(name, bound))
                        throw new BuildFailedException("Could not set leaderboard pages on " + udon.name);
                }
                else if (name == "m_ClientKey" && value is string &&
                         table.TryGetVariableValue("url", out VRCUrl submit) && IsLocalService(submit))
                {
                    if (!table.TrySetVariableValue(name, key))
                        throw new BuildFailedException("Could not set scoreboard client key on " + udon.name);
                }
            }
        }
    }

    static bool IsLocalService(VRCUrl url) =>
        !VRCUrl.IsNullOrEmpty(url) && url.Get().StartsWith(Endpoint, StringComparison.Ordinal);

    static VRCUrl Bind(VRCUrl url, string key)
    {
        if (!IsLocalService(url)) return url;
        string address = url.Get();
        // Base64 itself can contain slashes. Start at the JSON prefix.
        int start = address.IndexOf("/eyJ", StringComparison.Ordinal);
        if (start < 0) return url;
        string payload = address.Substring(++start);
        bool marker = address.Contains("/metrics/genericMetric/");
        if (marker) payload = payload.Remove(15, 1);
        string json = Encoding.UTF8.GetString(Convert.FromBase64String(payload));
        if (!json.Contains(Placeholder)) return url;
        string escaped = key.Replace("\\", "\\\\").Replace("\"", "\\\"");
        payload = Convert.ToBase64String(Encoding.UTF8.GetBytes(json.Replace(Placeholder, escaped)));
        if (marker) payload = payload.Insert(15, "a");
        return new VRCUrl(address.Substring(0, start) + payload);
    }
}
