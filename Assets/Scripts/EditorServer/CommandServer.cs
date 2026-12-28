using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;

namespace Aralik.EditorServer
{
    /// Batch-mode command loop: runs static editor methods named in files dropped into the -aralikServer folder.
    [InitializeOnLoad]
    public static class CommandServer
    {
        static readonly string folder;
        static readonly List<string> compileMessages = new List<string>();
        static double nextPoll;

        static CommandServer()
        {
            string[] args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-aralikServer");
            if (index < 0 || index + 1 >= args.Length) return;
            folder = args[index + 1];
            if (AssetDatabase.IsAssetImportWorkerProcess()) return;
            CompilationPipeline.compilationStarted += _ => compileMessages.Clear();
            CompilationPipeline.assemblyCompilationFinished += (path, messages) =>
                compileMessages.AddRange(messages.Where(m => m.type == CompilerMessageType.Error).Select(m => m.message));
            CompilationPipeline.compilationFinished += _ =>
                File.WriteAllLines(Path.Combine(folder, "compile.txt"), compileMessages.Distinct().Take(60));
            EditorApplication.update += Poll;
            File.WriteAllText(Path.Combine(folder, "ready.txt"), DateTime.Now.ToString("O"));
        }

        static void Poll()
        {
            if (EditorApplication.timeSinceStartup < nextPoll || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            nextPoll = EditorApplication.timeSinceStartup + 0.15;
            string file = Directory.GetFiles(folder, "*.cmd").OrderBy(f => f).FirstOrDefault();
            if (file == null) return;
            string[] lines = File.ReadAllLines(file);
            File.Delete(file);
            string output = Path.ChangeExtension(file, ".out");
            var log = new StringBuilder();
            Application.LogCallback capture = (message, stack, type) =>
            {
                if (type == LogType.Log || type == LogType.Warning) log.AppendLine((type == LogType.Warning ? "[W] " : "") + message);
                else log.AppendLine($"[{type}] {message}\n{string.Join("\n", (stack ?? "").Split('\n').Take(6))}");
            };
            Application.logMessageReceived += capture;
            try
            {
                foreach (string line in lines.Where(l => l.Trim().Length > 0)) Run(line.Trim(), log);
                log.AppendLine("OK");
            }
            catch (Exception e)
            {
                Exception inner = e is TargetInvocationException && e.InnerException != null ? e.InnerException : e;
                log.AppendLine("FAILED " + inner);
            }
            Application.logMessageReceived -= capture;
            File.WriteAllText(output + ".tmp", log.ToString());
            if (File.Exists(output)) File.Delete(output);
            File.Move(output + ".tmp", output);
        }

        static void Run(string line, StringBuilder log)
        {
            string[] parts = line.Split('|').Select(p => p.Trim()).ToArray();
            if (parts[0] == "refresh")
            {
                AssetDatabase.Refresh();
                log.AppendLine(EditorApplication.isCompiling ? "COMPILING" : "REFRESHED");
                return;
            }
            if (parts[0] == "exit")
            {
                EditorApplication.delayCall += () => EditorApplication.Exit(0);
                return;
            }
            int dot = parts[0].LastIndexOf('.');
            string typeName = parts[0].Substring(0, dot);
            string methodName = parts[0].Substring(dot + 1);
            Type type = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(typeName)).FirstOrDefault(t => t != null)
                        ?? throw new Exception("type not found: " + typeName);
            MethodInfo method = type.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                .FirstOrDefault(m => m.Name == methodName && m.GetParameters().Length == parts.Length - 1)
                ?? throw new Exception("method not found: " + parts[0]);
            object[] values = method.GetParameters().Select((p, i) => Convert.ChangeType(parts[i + 1], p.ParameterType,
                System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            object result = method.Invoke(null, values);
            if (result != null) log.AppendLine(result.ToString());
        }
    }
}
