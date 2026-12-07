using Autodesk.AutoCAD.ApplicationServices;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace MyTools;

public static class Out
{
    public static void Line(string text) =>
        AcApp.DocumentManager.MdiActiveDocument?.Editor.WriteMessage("\n" + text);
}
