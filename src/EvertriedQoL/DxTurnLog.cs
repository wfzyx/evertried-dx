using System.IO;
using UnityEngine;

namespace EvertriedQoL
{
    /// <summary>
    /// The game logs its turn sequence ("---Waiting for movements---", "Action finished for X", "Time tolerance
    /// for movements elapsed", ...) only to its hidden in-game debug console. This copies those messages into
    /// Player.log so a turn that never ends shows the step it stopped at.
    /// Hook: DebugConsoleUI.Log(string, MessageLogType) prologue.
    /// Test aid: while /tmp/evertried-dx-throw exists, the next player attack throws inside its animation coroutine
    /// (where a real crash froze a run) and the file is removed; the coroutine safety net (DxGuard) must end that
    /// coroutine and the turn must carry on.
    /// </summary>
    public static class DxTurnLog
    {
        private const string ThrowFlag = "/tmp/evertried-dx-throw";

        public static void Forward(string message, MessageLogType type)
        {
            if (type == MessageLogType.TrackerLog)
            {
                return;
            }
            Debug.Log("[Console " + type + "] " + message);
            if (message == "Player attack animation began" && File.Exists(ThrowFlag))
            {
                File.Delete(ThrowFlag);
                throw new System.InvalidOperationException("EvertriedQoL test exception (" + ThrowFlag + ")");
            }
        }
    }
}
