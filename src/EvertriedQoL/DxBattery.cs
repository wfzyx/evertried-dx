using System;
using UnityEngine;

namespace EvertriedQoL
{
    /// <summary>
    /// Battery (1 random skill costs 1 less from Focus Lv 5; Generator: every skill from Focus Lv 10) picks its slots
    /// only on floor start, on a Focus tier change, or when Battery leaves a slot. Two gaps:
    /// - PlayerStatus.AddModifier asks for the slots before Battery is in the modifier list (and SetModifier does not
    ///   ask at all when Battery replaces another modifier), so a newly gained Battery did nothing until the next floor
    ///   or Focus tier change.
    /// - PlayerCombat.SetSkill keeps the slot indexes: a skill swapped into the Battery slot inherited the discount
    ///   (useless if it costs 1) and the skill swapped out lost it; with Generator a new skill was not covered.
    /// Hooks: AddModifier/SetModifier prologue + epilogue, SetSkill epilogue.
    /// </summary>
    public static class DxBattery
    {
        private static int depth;
        private static bool hadBattery;

        private static bool HasBattery(PlayerStatus status)
        {
            return status != null && status.Modifiers != null && status.Modifiers.Contains(ModifierType.Battery);
        }

        private static int depthFrame = -1;

        public static void ModifierChanging(PlayerStatus status)
        {
            if (depthFrame != Time.frameCount)
            {
                depth = 0; // a call that threw on an earlier frame never ran its epilogue
                depthFrame = Time.frameCount;
            }
            if (depth++ == 0)
            {
                hadBattery = HasBattery(status);
            }
        }

        public static void ModifierChanged(PlayerStatus status)
        {
            if (--depth != 0 || Off())
            {
                return; // SetModifier calls AddModifier; act once, on the outer call
            }
            try
            {
                if (!hadBattery && HasBattery(status))
                {
                    PlayerCharacter player = PlayerCharacter.Instance;
                    if (player != null && player.Combat != null)
                    {
                        player.Combat.SetBatteryIndexes();
                        Debug.Log("[EvertriedQoL] Battery gained; slots " + Slots(player.Combat));
                    }
                }
            }
            catch (Exception e)
            {
                Debug.Log("[EvertriedQoL] Battery refresh after a modifier change failed: " + e.Message);
            }
        }

        public static void SkillChanged(PlayerCombat combat, int index)
        {
            try
            {
                PlayerCharacter player = PlayerCharacter.Instance;
                if (combat == null || player == null || !HasBattery(player.Status) || Off())
                {
                    return;
                }
                int tier = ScriptableSingleton<SkillPresets>.Instance.GetUnlockedEffects(ModifierType.Battery);
                if (tier <= 0)
                {
                    return;
                }
                int[] slots = combat.BatterySlotIndexes ?? new int[0];
                if (tier == 1 && slots.Length == 1 && slots[0] != index && Qualifies(combat, slots[0]))
                {
                    return; // the random pick is still a valid skill: keep it
                }
                combat.SetBatteryIndexes();
                Debug.Log("[EvertriedQoL] Skill #" + (index + 1) + " changed; Battery slots " + Slots(combat));
            }
            catch (Exception e)
            {
                Debug.Log("[EvertriedQoL] Battery refresh after a skill change failed: " + e.Message);
            }
        }

        private const string TestFlag = "/tmp/evertried-dx-battery";

        /// <summary>Test aid: /tmp/evertried-dx-battery-off turns the fix off, to see the game's own behaviour.</summary>
        private static bool Off()
        {
            return System.IO.File.Exists(TestFlag + "-off");
        }

        /// <summary>Test aid, floor start (FreeFloors.OnAfterLevelStart): while /tmp/evertried-dx-battery exists,
        /// floor 1 puts a 2+ cost skill in #1, sets Focus Lv 5 and gains Battery (Battery must be on #1), adds a 2+ cost
        /// #2 (Battery must stay on #1) and swaps #1 for a 1-cost skill (Battery must move to #2).</summary>
        public static void TestStep(LevelManager level)
        {
            if (!System.IO.File.Exists(TestFlag) || level == null)
            {
                return;
            }
            try
            {
                PlayerCharacter player = PlayerCharacter.Instance;
                PlayerCombat combat = player.Combat;
                SkillTreeData[] skills = combat.CurrentSkills;
                string costs = "";
                for (int i = 0; i < skills.Length; i++)
                {
                    costs += " #" + (i + 1) + "=" + (skills[i] != null ? skills[i].name + ":" + skills[i].ActiveSkill.ChargesRequirement : "-");
                }
                Debug.Log("[EvertriedQoL] Battery test, floor " + (level.LevelIndex + 1) + ", skills" + costs);
                if (level.LevelIndex == 0)
                {
                    combat.SetSkill(0, FindTree(skills, true, null));
                    ReferenceSingleton<FocusMeter>.Instance.SetTier(5);
                    Debug.Log("[EvertriedQoL] Battery test: Focus Lv " + ReferenceSingleton<FocusMeter>.Instance.FocusTierIndex
                        + ", skill #1 " + Name(combat, 0) + ", slots before gaining Battery " + Slots(combat));
                    player.Status.AddModifier(ModifierType.Battery);
                    Debug.Log("[EvertriedQoL] Battery test: slots after gaining Battery " + Slots(combat));
                    combat.SetBatteryIndexes(); // what the next floor start does, so the swap steps start from a set slot
                    combat.AddSkillSlot();
                    combat.SetSkill(1, FindTree(combat.CurrentSkills, true, null));
                    Debug.Log("[EvertriedQoL] Battery test: added #2 " + Name(combat, 1) + ", slots " + Slots(combat) + " (expect #1 kept)");
                    combat.SetSkill(0, FindTree(combat.CurrentSkills, false, null));
                    Debug.Log("[EvertriedQoL] Battery test: swapped #1 for 1-cost " + Name(combat, 0) + ", slots " + Slots(combat) + " (expect #2)");
                }
            }
            catch (Exception e)
            {
                Debug.Log("[EvertriedQoL] Battery test failed: " + e);
            }
        }

        private static SkillTreeData FindTree(SkillTreeData[] exclude, bool expensive, SkillTreeData fallback)
        {
            foreach (SkillTreeData tree in ScriptableSingleton<PlayerProfile>.Instance.SkillTrees)
            {
                if (tree != null && !tree.IsUltimate && Array.IndexOf(exclude, tree) < 0 && tree.ActiveSkill != null
                    && (tree.ActiveSkill.ChargesRequirement > 1) == expensive)
                {
                    return tree;
                }
            }
            return fallback;
        }

        private static string Name(PlayerCombat combat, int index)
        {
            SkillTreeData[] skills = combat.CurrentSkills;
            return index < skills.Length && skills[index] != null ? skills[index].name + ":" + skills[index].ActiveSkill.ChargesRequirement : "-";
        }

        private static bool Qualifies(PlayerCombat combat, int index)
        {
            SkillTreeData[] skills = combat.CurrentSkills;
            return skills != null && index >= 0 && index < skills.Length && skills[index] != null
                && skills[index].ActiveSkill != null && skills[index].ActiveSkill.ChargesRequirement > 1;
        }

        private static string Slots(PlayerCombat combat)
        {
            int[] slots = combat.BatterySlotIndexes ?? new int[0];
            SkillTreeData[] skills = combat.CurrentSkills;
            string text = "[";
            for (int i = 0; i < slots.Length; i++)
            {
                text += (i > 0 ? ", " : "") + "#" + (slots[i] + 1);
                if (skills != null && slots[i] >= 0 && slots[i] < skills.Length && skills[slots[i]] != null)
                {
                    text += " " + skills[slots[i]].name;
                }
            }
            return text + "]";
        }
    }
}
