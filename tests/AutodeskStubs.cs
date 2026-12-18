using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;

namespace Autodesk.AutoCAD.Runtime
{
    [Flags]
    public enum CommandFlags { Modal = 0, Transparent = 1 }

    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
    public sealed class CommandMethodAttribute : Attribute
    {
        public CommandMethodAttribute(string name) : this(name, CommandFlags.Modal) { }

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
        public Database Database { get; } = new Database();
        public string CommandInProgress { get; set; }
    }

    public class Editor
    {
        public List<string> Messages { get; } = new List<string>();
        public void WriteMessage(string message) => Messages.Add(message);

        // Like AutoCAD, GetPoint answers in the current UCS. The matrix maps UCS to world.
        public Matrix3d CurrentUserCoordinateSystem { get; set; }
        public Queue<Point3d> Picks { get; } = new Queue<Point3d>();
        public PromptPointResult GetPoint(PromptPointOptions options) => Picks.Count == 0
            ? new PromptPointResult { Status = PromptStatus.None }
            : new PromptPointResult { Status = PromptStatus.OK, Value = Picks.Dequeue() };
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

namespace Autodesk.AutoCAD.Geometry
{
    public readonly record struct Point3d(double X, double Y, double Z)
    {
        public Point3d TransformBy(Matrix3d matrix) => matrix.Apply(this);
    }

    // A rotation about Z followed by a move, enough for a plan-view UCS.
    public readonly record struct Matrix3d(double Degrees, double X, double Y)
    {
        public Point3d Apply(Point3d point)
        {
            var (sin, cos) = Math.SinCos(Degrees * Math.PI / 180);
            return new Point3d(X + point.X * cos - point.Y * sin, Y + point.X * sin + point.Y * cos, point.Z);
        }
    }
}

namespace Autodesk.AutoCAD.EditorInput
{
    public enum PromptStatus { OK, None }

    public class PromptPointOptions
    {
        public PromptPointOptions(string message) { }
        public bool AllowNone { get; set; }
    }

    public class PromptPointResult
    {
        public PromptStatus Status { get; init; }
        public Point3d Value { get; init; }
    }
}

namespace Autodesk.AutoCAD.DatabaseServices
{
    public enum OpenMode { ForRead }

    public readonly record struct ObjectId(object Target)
    {
        public bool IsNull => Target == null;
    }

    public class Database
    {
        public TransactionManager TransactionManager { get; } = new TransactionManager();
    }

    public class TransactionManager
    {
        public Transaction StartTransaction() => new Transaction();
    }

    public sealed class Transaction : IDisposable
    {
        public object GetObject(ObjectId id, OpenMode mode) => id.Target;
        public void Commit() { }
        public void Dispose() { }
    }
}

namespace Autodesk.Civil
{
    public class PointNotOnEntityException : System.Exception { }
}

namespace Autodesk.Civil.DatabaseServices
{
    public class Surface
    {
        public string Name { get; init; }
        public Func<double, double, double> Elevation { get; init; }
        public double FindElevationAtXY(double x, double y) => Elevation(x, y);
    }
}

namespace MyTools
{
    public static class Ask
    {
        public static object Picked { get; set; }
        public static ObjectId PickOne<T>(string message) => new ObjectId(Picked);
    }
}
