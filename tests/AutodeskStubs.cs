using System;
using System.Collections.Generic;

namespace Autodesk.AutoCAD.Runtime
{
    [Flags]
    public enum CommandFlags { Modal = 0, Transparent = 1 }

    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
    public sealed class CommandMethodAttribute : Attribute
    {
        public CommandMethodAttribute(string name, CommandFlags flags)
        {
            GlobalName = name;
            Flags = flags;
        }

        public string GlobalName { get; }
        public CommandFlags Flags { get; }
    }
}

namespace Autodesk.AutoCAD.ApplicationServices
{
    public class Document
    {
        public Editor Editor { get; } = new Editor();
        public string CommandInProgress { get; set; }
    }

    public class Editor
    {
        public List<string> Messages { get; } = new List<string>();
        public void WriteMessage(string message) => Messages.Add(message);
    }

    public class DocumentManager
    {
        public Document MdiActiveDocument { get; } = new Document();
    }

    public static class Application
    {
        public static DocumentManager DocumentManager => Core.Application.DocumentManager;
    }
}

namespace Autodesk.AutoCAD.ApplicationServices.Core
{
    public static class Application
    {
        public static DocumentManager DocumentManager { get; } = new DocumentManager();
        public static event EventHandler Idle;
        public static void RaiseIdle() => Idle?.Invoke(null, EventArgs.Empty);
    }
}

namespace Autodesk.AutoCAD.Internal
{
    using Runtime;

    public delegate void CommandCallback();

    public static class Utils
    {
        public static readonly Dictionary<string, CommandCallback> Commands =
            new Dictionary<string, CommandCallback>(StringComparer.OrdinalIgnoreCase);
        public static Func<string, CommandFlags, bool> Refuse { get; set; }

        public static void AddCommand(string group, string name, string localName, CommandFlags flags, CommandCallback callback)
        {
            if (Refuse?.Invoke(name, flags) == true)
                throw new InvalidOperationException("Injected registration failure.");
            Commands.Add(name, callback);
        }

        public static void RemoveCommand(string group, string name)
        {
            if (!Commands.Remove(name))
                throw new InvalidOperationException("Unknown test command.");
        }
    }
}
