using System;
using UnityEngine;

namespace EvertriedQoL
{
    /// <summary>
    /// Mastery progress lives in memory (PlayerProfile) and the game writes it only when the scene changes. Its
    /// SaveHandler writes once per scene and blocks every later save ("Blocked repeating save"), and the next scene's
    /// SaveHandler reloads every save object from PlayerPrefs. So one extra full save mid-run (the old Disable Focus
    /// Timer row called SaveObjects) silently dropped all mastery gained after it, and a frozen game that is killed
    /// loses every cast since the last menu visit.
    /// This writes single save objects straight to PlayerPrefs without touching the handler's once-per-scene flag:
    /// the settings row writes only GameData, and every floor start writes PlayerProfile (mastery xp, known skills,
    /// enemies), so a freeze costs at most the current floor.
    /// </summary>
    public static class DxSave
    {
        /// <summary>Writes one save object's keys and flushes PlayerPrefs; the scene's own saves still run.</summary>
        public static void Persist(ISaveObject saveObject, string what)
        {
            try
            {
                SaveHandler handler = UnityEngine.Object.FindObjectOfType<SaveHandler>();
                if (handler == null || saveObject == null)
                {
                    return;
                }
                handler.SetValues(saveObject);
                SaveHandler.Save();
            }
            catch (Exception e)
            {
                Debug.Log("[EvertriedQoL] Could not save " + what + ": " + e.Message);
            }
        }

        private const string XpFlag = "/tmp/evertried-dx-xp";

        /// <summary>Floor start checkpoint (FreeFloors.OnAfterLevelStart).
        /// Test aid: while /tmp/evertried-dx-xp exists, each floor start first adds 1 xp to Bomb_Tree in memory,
        /// so the prefs file must show it right away and keep it across game over and the main menu.</summary>
        public static void Checkpoint()
        {
            PlayerProfile profile = ScriptableSingleton<PlayerProfile>.Instance;
            if (profile != null && System.IO.File.Exists(XpFlag))
            {
                foreach (SkillTreeData tree in profile.SkillTrees)
                {
                    if (tree != null && tree.name == "Bomb_Tree")
                    {
                        tree.ChangeXpAmount(1);
                        Debug.Log("[EvertriedQoL] Test: Bomb_Tree xp now " + tree.XpTotal);
                    }
                }
            }
            Persist(profile, "mastery progress");
        }
    }
}
