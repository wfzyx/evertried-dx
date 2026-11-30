using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace EvertriedQoL
{
    /// <summary>
    /// Freeze guards. The game runs each turn as a chain of coroutines, each waiting on the next. When one of them
    /// throws, Unity stops it and never resumes the coroutine waiting on it, so a single exception anywhere in a turn
    /// leaves the game waiting forever (input locked, music playing). The patcher wraps the MoveNext of every
    /// coroutine in the game so an exception ends that coroutine as if it had finished, and logs it; the rest of
    /// the turn then carries on. The other members fix the specific crashes seen in Player.log.
    /// </summary>
    public static class DxGuard
    {
        private const int MaxLogged = 200;
        private const float RecoveryDelay = 5f;
        private static int caught;
        private static bool actionOpen;
        private static int actionSerial;
        private static bool recoveryPending;

        /// <summary>TurnHandler.OnPlayerAction prologue: the player started an action and the game is locked.</summary>
        public static void PlayerActionStarted()
        {
            actionOpen = true;
            actionSerial++;
        }

        /// <summary>TurnHandler.OnPlayerActionEnd and OnLevelReestart prologue: the action was handed on.</summary>
        public static void PlayerActionEnded()
        {
            actionOpen = false;
        }

        /// <summary>Catch handler of every wrapped coroutine MoveNext; the wrapper then returns false.</summary>
        public static void CoroutineThrew(Exception e, object routine)
        {
            caught++;
            if (caught <= MaxLogged) // a coroutine throwing every frame must not flood the log
            {
                string text = e != null ? e.ToString() : "null";
                if (text.Length > 3000)
                {
                    text = text.Substring(0, 3000) + " ...";
                }
                Debug.Log("[EvertriedQoL] Coroutine " + (routine != null ? routine.GetType().FullName : "?")
                    + " threw and was ended so the game does not wait on it forever (#" + caught + "): " + text);
            }
            // A player action (attack, move, skill) ends by raising OnPlayerActionEnd from its own coroutine; if that
            // coroutine died first the game stays locked. Raise it if nothing else does in the next few seconds.
            if (actionOpen && !recoveryPending)
            {
                recoveryPending = true;
                DxHost.EnsureCreated();
                DxHost.Run(RecoverAction(actionSerial));
            }
        }

        private static IEnumerator RecoverAction(int serial)
        {
            yield return new WaitForSeconds(RecoveryDelay);
            recoveryPending = false;
            if (!actionOpen || serial != actionSerial)
            {
                yield break; // the action ended on its own
            }
            LevelManager level = ReferenceSingleton<LevelManager>.Instance;
            PlayerCharacter player = PlayerCharacter.Instance;
            if (level == null || player == null || !level.SetupDone || level.InTransition || player.HealthPoints <= 0)
            {
                yield break;
            }
            Debug.Log("[EvertriedQoL] The player action never ended after a coroutine crash; ending it so the turn goes on");
            GameplayEvents events = ReferenceSingleton<GameplayEvents>.Instance;
            if (events != null && events.OnPlayerActionEnd != null)
            {
                events.OnPlayerActionEnd();
            }
        }

        // --- Electric hazards: Hazard_Electric.MoveToTile rebuilds its link before it leaves its tile; the link puts a
        // damage cell on the tile it is still standing on, the cell damages it, the damage pushes it into MoveToTile
        // again, and so on until the stack overflows (every turn it stays there). Damage during its own move is ignored.
        private static readonly Dictionary<int, int> MovingSince = new Dictionary<int, int>();
        private static int lastIgnoredFrame = -1;

        /// <summary>Hazard_Electric.MoveToTile prologue.</summary>
        public static void ElectricMoveBegin(Hazard_Electric hazard)
        {
            if (hazard != null)
            {
                MovingSince[hazard.GetInstanceID()] = Time.frameCount;
            }
        }

        /// <summary>Hazard_Electric.MoveToTile epilogue.</summary>
        public static void ElectricMoveEnd(Hazard_Electric hazard)
        {
            if (hazard != null)
            {
                MovingSince.Remove(hazard.GetInstanceID());
            }
        }

        /// <summary>Hazard_Electric.ApplyDamage prologue: true = ignore this damage.</summary>
        public static bool ElectricIgnoresDamage(Hazard_Electric hazard)
        {
            int frame;
            if (hazard == null || !MovingSince.TryGetValue(hazard.GetInstanceID(), out frame))
            {
                return false;
            }
            if (frame != Time.frameCount)
            {
                MovingSince.Remove(hazard.GetInstanceID()); // a move that threw never ran its epilogue
                return false;
            }
            if (lastIgnoredFrame != Time.frameCount)
            {
                lastIgnoredFrame = Time.frameCount;
                Debug.Log("[EvertriedQoL] " + hazard.name + " was hit by its own electric link while moving; ignored");
            }
            return true;
        }

        // --- Defective enemies: TurnHandler.TrimDefectiveEnemies pools an enemy whose tile no longer points at it
        // (e.g. a Dasher blocked mid-dash), but the tile that does still point at it keeps it. Attacking that tile later
        // hits a pooled, inactive enemy and the attack never finishes. Free every tile it still occupies first.

        /// <summary>Replaces PoolHandler.StoreObject in TurnHandler.TrimDefectiveEnemies.</summary>
        public static void StoreDefective(PoolHandler pool, GameObject obj)
        {
            try
            {
                CharacterBase character = obj != null ? obj.GetComponent<CharacterBase>() : null;
                LevelAssembler assembler = LevelAssembler.Instance;
                if (character != null && assembler != null)
                {
                    Tile[] tiles = assembler.GetTiles();
                    for (int i = 0; i < tiles.Length; i++)
                    {
                        if (tiles[i] != null && tiles[i].Character == character)
                        {
                            Debug.Log("[EvertriedQoL] Defective " + character.name + " still occupied " + tiles[i].name + "; freed it");
                            tiles[i].SetOccupyingCharacter(null);
                        }
                    }
                }
            }
            catch (Exception e)
            {
                Debug.Log("[EvertriedQoL] Could not free the tiles of a defective enemy: " + e.Message);
            }
            pool.StoreObject(obj);
        }

        // --- Projectiles: BallistaArrow and IceProjectile look the direction up among the four neighbours and index
        // arrays with the result; a zero or diagonal direction gives -1 and throws. Skip the alignment instead.

        /// <summary>AlignWithDirection prologue: true = skip it.</summary>
        public static bool NotCardinal(Vector2Int direction)
        {
            if (Mathf.Abs(direction.x) + Mathf.Abs(direction.y) == 1)
            {
                return false;
            }
            Debug.Log("[EvertriedQoL] Projectile direction " + direction + " is not one of the four directions; not aligning it");
            return true;
        }
    }
}
