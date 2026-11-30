using System;
using UnityEngine;
using UnityEngine.SceneManagement;

public class LobbyMenu : MonoBehaviour
{
    static bool s_commandLineUsed;

    // -autostart opens the room as host, -autojoin joins the room at -ip. For quick tests.
    // Only the first time, so going back to the menu does not join again
    void Start()
    {
        if (s_commandLineUsed) return;
        s_commandLineUsed = true;

        string[] args = Environment.GetCommandLineArgs();
        if (Array.IndexOf(args, "-autostart") >= 0) LoadScene("S_Create");
        else if (Array.IndexOf(args, "-autojoin") >= 0) LoadScene("S_Join");
    }

    public void LoadScene(string sceneName)
    {
        SceneManager.LoadScene(sceneName);
    }

    public void Quit()
    {
        Application.Quit();
    }
}
