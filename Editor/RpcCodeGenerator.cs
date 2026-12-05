using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// 扫描工程里对 ClientRpc / ServerRpc 的调用点，生成非泛型 partial 重载。
/// - Invoke：生成强类型参数版本，直接调用 *Serializer，不经过任何反射
/// - AddListener：生成 Action&lt;...&gt; 重载，内部把 Delegate 转成对应 Action 后调用
/// - 同一个 rpcId 的多个 AddListener 回调签名不一致时直接报错
///
/// 生成目录：插件根目录下的 Gen（通过 ENS.asmref 并入 ENS 程序集）。
/// </summary>
internal static class RpcCodeGeneratorCore
{
    private sealed class RpcSignature
    {
        internal bool IsClient;
        internal string[] TypeNames;
        internal string[] SerializerNames;
        internal string Key;
    }

    /// <summary>
    /// 生成非泛型重载。projectRoot 为含 Assets 的目录，pluginRoot 为 ENS-Netcode 目录。
    /// 冲突时抛异常，不写文件。返回生成结果摘要。
    /// </summary>
    internal static string Generate(string projectRoot, string pluginRoot)
    {
        string assets = Path.Combine(projectRoot, "Assets");
        string genDir = Path.Combine(pluginRoot, "Gen");
        Directory.CreateDirectory(genDir);

        if (!Directory.Exists(assets))
            throw new DirectoryNotFoundException("找不到 Assets 目录：" + assets);

        var files = Directory.EnumerateFiles(assets, "*.cs", SearchOption.AllDirectories)
            .Where(f => !IsUnderGen(f, pluginRoot))
            .ToArray();

        var trees = new List<SyntaxTree>(files.Length);
        foreach (string file in files)
        {
            string text;
            try { text = File.ReadAllText(file); }
            catch { continue; }
            trees.Add(CSharpSyntaxTree.ParseText(text,
                new CSharpParseOptions(LanguageVersion.Latest), file));
        }

        var references = new List<MetadataReference>();
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (assembly.IsDynamic || string.IsNullOrEmpty(assembly.Location)) continue;
            try { references.Add(MetadataReference.CreateFromFile(assembly.Location)); }
            catch { }
        }

        var compilation = CSharpCompilation.Create("RpcCodeGenScan", trees, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var clientInvokes = new Dictionary<string, RpcSignature>();
        var serverInvokes = new Dictionary<string, RpcSignature>();
        var clientListeners = new Dictionary<string, RpcSignature>();
        var serverListeners = new Dictionary<string, RpcSignature>();

        // (isClient, rpcId) -> 签名 key，仅对可解析为常量的 id 做冲突检测
        var listenerIds = new Dictionary<string, string>();
        int unresolved = 0;

        foreach (SyntaxTree tree in trees)
        {
            SemanticModel model = compilation.GetSemanticModel(tree);
            foreach (InvocationExpressionSyntax invocation in
                     tree.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                var member = invocation.Expression as MemberAccessExpressionSyntax;
                if (member == null) continue;
                string method = member.Name.Identifier.Text;
                if (method != "Invoke" && method != "AddListener") continue;

                string ownerText = member.Expression.ToString();
                int dot = ownerText.LastIndexOf('.');
                string owner = dot >= 0 ? ownerText.Substring(dot + 1) : ownerText;
                if (owner.StartsWith("global::", StringComparison.Ordinal))
                    owner = owner.Substring("global::".Length);

                bool isClient;
                if (owner == "ClientRpc") isClient = true;
                else if (owner == "ServerRpc") isClient = false;
                else continue;

                bool isInvoke = method == "Invoke";
                var args = invocation.ArgumentList.Arguments;

                // id 位置：Invoke client = 1，Invoke server / AddListener = 0
                int idIndex = isInvoke && isClient ? 1 : 0;
                // func 位置：Invoke client = 2，其余 = 1
                int funcIndex = isInvoke && isClient ? 2 : 1;
                if (args.Count <= funcIndex) { unresolved++; continue; }

                ITypeSymbol[] types = isInvoke
                    ? ResolveInvokeTypes(model, args.ToArray(), funcIndex)
                    : ResolveListenerTypes(model, args[funcIndex].Expression, invocation, !isClient);

                if (types == null) { unresolved++; continue; }
                if (types.Length > 6) { unresolved++; continue; }

                var sig = new RpcSignature
                {
                    IsClient = isClient,
                    TypeNames = types.Select(TypeName).ToArray(),
                    SerializerNames = types.Select(SerializerName).ToArray()
                };
                sig.Key = string.Join("|", sig.TypeNames);

                Dictionary<string, RpcSignature> target = isInvoke
                    ? (isClient ? clientInvokes : serverInvokes)
                    : (isClient ? clientListeners : serverListeners);
                if (!target.ContainsKey(sig.Key)) target.Add(sig.Key, sig);

                if (!isInvoke && args.Count > idIndex)
                {
                    Optional<object> constValue = model.GetConstantValue(args[idIndex].Expression);
                    if (constValue.HasValue)
                    {
                        string idKey = (isClient ? "C:" : "S:") + Convert.ToByte(constValue.Value);
                        if (listenerIds.TryGetValue(idKey, out string oldKey) && oldKey != sig.Key)
                        {
                            var line = tree.GetLineSpan(invocation.Span).StartLinePosition.Line + 1;
                            throw new Exception(string.Format(
                                "RPC 代码生成失败：{0}:{1} 同一个 rpcId({2}) 注册了参数类型不一致的回调：{3} 与 {4}",
                                tree.FilePath, line, constValue.Value, oldKey, sig.Key));
                        }
                        listenerIds[idKey] = sig.Key;
                    }
                }
            }
        }

        File.WriteAllText(Path.Combine(genDir, "ClientRpc.Gen.cs"),
            Render("ClientRpc", clientInvokes.Values, clientListeners.Values, true), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(genDir, "ServerRpc.Gen.cs"),
            Render("ServerRpc", serverInvokes.Values, serverListeners.Values, false), new UTF8Encoding(false));

        return string.Format(
            "生成完成：ClientRpc Invoke {0} 组 / AddListener {1} 组，ServerRpc Invoke {2} 组 / AddListener {3} 组，无法解析调用 {4} 处；输出 {5}",
            clientInvokes.Count, clientListeners.Count, serverInvokes.Count, serverListeners.Count,
            unresolved, genDir);
    }

    private static bool IsUnderGen(string file, string pluginRoot)
    {
        string gen = Path.GetFullPath(Path.Combine(pluginRoot, "Gen"));
        string full = Path.GetFullPath(file);
        return full.StartsWith(gen + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Invoke 的业务参数类型来自实参（func 只是标记，类型是 Delegate）</summary>
    private static ITypeSymbol[] ResolveInvokeTypes(SemanticModel model, ArgumentSyntax[] args, int funcIndex)
    {
        var list = new List<ITypeSymbol>();
        for (int i = funcIndex + 1; i < args.Length; i++)
        {
            ITypeSymbol type = model.GetTypeInfo(args[i].Expression).Type;
            if (type == null) return null;
            // 末尾的 Delivery 实参不是业务参数
            if (type.ToDisplayString() == "Delivery" && i == args.Length - 1) break;
            list.Add(type);
        }
        return list.ToArray();
    }

    /// <summary>AddListener 的业务参数类型来自回调委托本身</summary>
    private static ITypeSymbol[] ResolveListenerTypes(SemanticModel model, ExpressionSyntax expr,
        InvocationExpressionSyntax invocation, bool isServer)
    {
        ITypeSymbol[] types = null;

        // 1. 委托变量 / 显式强转：Action 或 Action<...>
        var delegateType = model.GetTypeInfo(expr).Type as INamedTypeSymbol;
        if (delegateType != null)
        {
            if (delegateType.TypeArguments.Length > 0)
                types = delegateType.TypeArguments.ToArray();
            else if (delegateType.ToDisplayString() == "System.Action")
                types = new ITypeSymbol[0];
        }

        // 2. 显式泛型调用 AddListener<int>(...)
        if (types == null)
        {
            GenericNameSyntax generic = null;
            var member = invocation.Expression as MemberAccessExpressionSyntax;
            if (member != null) generic = member.Name as GenericNameSyntax;
            if (generic == null) generic = invocation.Expression as GenericNameSyntax;
            if (generic != null)
                types = generic.TypeArgumentList.Arguments
                    .Select(a => model.GetTypeInfo(a).Type).Where(t => t != null).ToArray();
        }

        // 3. 方法组
        if (types == null)
        {
            var group = model.GetMemberGroup(expr);
            if (group.Length > 0 && group[0] is IMethodSymbol groupMethod)
                types = groupMethod.Parameters.Select(p => p.Type).ToArray();
        }

        // 4. 显式参数类型的 lambda
        if (types == null)
        {
            ParenthesizedLambdaExpressionSyntax lambda = expr as ParenthesizedLambdaExpressionSyntax;
            if (lambda != null)
            {
                var ps = new List<ITypeSymbol>();
                foreach (ParameterSyntax p in lambda.ParameterList.Parameters)
                {
                    ITypeSymbol t = model.GetTypeInfo(p).Type;
                    if (t == null && p.Type != null) t = model.GetTypeInfo(p.Type).Type;
                    if (t == null) return null;
                    ps.Add(t);
                }
                types = ps.ToArray();
            }
        }

        if (types == null) return null;
        if (isServer)
        {
            // 服务器监听器前两参固定为 short clientId / int roomId
            if (types.Length < 2) return null;
            types = types.Skip(2).ToArray();
        }
        return types;
    }

    private static string TypeDisplayName(ITypeSymbol type)
    {
        string name = type.Name;
        if (!string.IsNullOrEmpty(name)) return name;
        // 符号无法解析时（例如扫描环境缺少 UnityEngine 程序集）退回显示名
        name = type.ToDisplayString();
        return string.IsNullOrEmpty(name) ? "object" : name;
    }

    private static string TypeName(ITypeSymbol type)
    {
        if (type is IArrayTypeSymbol array)
            return TypeName(array.ElementType) + "[" + new string(',', array.Rank - 1) + "]";

        var named = type as INamedTypeSymbol;
        if (named == null) return "global::" + TypeDisplayName(type);

        string name;
        bool keyword = true;
        switch (named.SpecialType)
        {
            case SpecialType.System_Boolean: name = "bool"; break;
            case SpecialType.System_Byte: name = "byte"; break;
            case SpecialType.System_SByte: name = "sbyte"; break;
            case SpecialType.System_Char: name = "char"; break;
            case SpecialType.System_Int16: name = "short"; break;
            case SpecialType.System_UInt16: name = "ushort"; break;
            case SpecialType.System_Int32: name = "int"; break;
            case SpecialType.System_UInt32: name = "uint"; break;
            case SpecialType.System_Int64: name = "long"; break;
            case SpecialType.System_UInt64: name = "ulong"; break;
            case SpecialType.System_Single: name = "float"; break;
            case SpecialType.System_Double: name = "double"; break;
            case SpecialType.System_String: name = "string"; break;
            default: name = TypeDisplayName(type); keyword = false; break;
        }

        if (keyword) return name;
        // 全局类型和 UnityEngine 类型统一输出为非限定名：
        // Unity 下由生成文件的 `using UnityEngine;` 解析，非 Unity 下走全局类型定义。
        if (named.ContainingNamespace == null || named.ContainingNamespace.IsGlobalNamespace ||
            named.ContainingNamespace.ToDisplayString() == "UnityEngine")
            return name;
        return "global::" + named.ContainingNamespace.ToDisplayString() + "." + name;
    }

    private static string SerializerName(ITypeSymbol type)
    {
        switch (type.SpecialType)
        {
            case SpecialType.System_Boolean: return "BoolSerializer";
            case SpecialType.System_Byte: return "ByteSerializer";
            case SpecialType.System_SByte: return "SbyteSerializer";
            case SpecialType.System_Char: return "CharSerializer";
            case SpecialType.System_Int16: return "ShortSerializer";
            case SpecialType.System_UInt16: return "UshortSerializer";
            case SpecialType.System_Int32: return "IntSerializer";
            case SpecialType.System_UInt32: return "UintSerializer";
            case SpecialType.System_Int64: return "LongSerializer";
            case SpecialType.System_UInt64: return "UlongSerializer";
            case SpecialType.System_Single: return "FloatSerializer";
            case SpecialType.System_Double: return "DoubleSerializer";
            case SpecialType.System_String: return "StringSerializer";
        }
        return TypeDisplayName(type) + "Serializer";
    }

    private static string Render(string className, IEnumerable<RpcSignature> invokes,
        IEnumerable<RpcSignature> listeners, bool isClient)
    {
        var sb = new StringBuilder();
        sb.AppendLine("// <auto-generated>");
        sb.AppendLine("// 由 Ens > Generate Rpc Code 生成，请勿手动修改。");
        sb.AppendLine("// </auto-generated>");
        sb.AppendLine("using System;");
        sb.AppendLine("#if UNITY_2017_1_OR_NEWER");
        sb.AppendLine("using UnityEngine;");
        sb.AppendLine("#endif");
        sb.AppendLine();
        sb.Append("public static partial class ").AppendLine(className);
        sb.AppendLine("{");

        bool first = true;
        foreach (RpcSignature sig in invokes.OrderBy(s => s.TypeNames.Length).ThenBy(s => s.Key))
        {
            if (!first) sb.AppendLine();
            first = false;
            RenderInvoke(sb, sig, isClient);
        }
        foreach (RpcSignature sig in listeners.OrderBy(s => s.TypeNames.Length).ThenBy(s => s.Key))
        {
            if (!first) sb.AppendLine();
            first = false;
            RenderListener(sb, sig, isClient);
        }

        sb.AppendLine("}");
        return sb.ToString();
    }

    private static string ActionType(RpcSignature sig, bool withIds)
    {
        var parts = new List<string>();
        if (withIds)
        {
            parts.Add("short");
            parts.Add("int");
        }
        parts.AddRange(sig.TypeNames);
        if (parts.Count == 0) return "Action";
        return "Action<" + string.Join(", ", parts) + ">";
    }

    private static void RenderInvoke(StringBuilder sb, RpcSignature sig, bool isClient)
    {
        sb.Append("    public static void Invoke(");
        if (isClient) sb.Append("int roomId, ");
        sb.Append("byte id, ").Append(ActionType(sig, false)).Append(" func");
        for (int i = 0; i < sig.TypeNames.Length; i++)
            sb.Append(", ").Append(sig.TypeNames[i]).Append(" p").Append(i + 1);
        sb.AppendLine(", Delivery delivery = Delivery.Reliable)");

        sb.Append("        => RpcWire.");
        if (isClient) sb.Append("CallClientDirect(roomId, id, delivery, ");
        else sb.Append("CallServerDirect(id, delivery, ");
        sb.AppendLine("delegate(byte[] b, ref int i)");
        sb.AppendLine("        {");
        for (int i = 0; i < sig.TypeNames.Length; i++)
        {
            sb.Append("            if (!").Append(sig.SerializerNames[i])
                .Append(".Serialize(p").Append(i + 1)
                .Append(", b, ref i)) throw new Exception(\"RPC 参数序列化失败：")
                .Append(sig.TypeNames[i]).AppendLine("\");");
        }
        sb.AppendLine("        });");
    }

    private static void RenderListener(StringBuilder sb, RpcSignature sig, bool isClient)
    {
        string actionType = ActionType(sig, !isClient);
        sb.Append("    public static void AddListener(byte id, ").Append(actionType).AppendLine(" func)");

        sb.Append("        => RpcWire.");
        if (isClient) sb.AppendLine("AddClientDirect(id, delegate(byte[] data, Segment s)");
        else sb.AppendLine("AddServerDirect(id, delegate(short clientId, int roomId, byte[] data, Segment s)");
        sb.AppendLine("        {");
        sb.AppendLine("            int i = s.StartIndex;");
        sb.AppendLine("            int invalid = s.StartIndex + s.Length;");
        for (int i = 0; i < sig.TypeNames.Length; i++)
        {
            sb.Append("            ").Append(sig.TypeNames[i]).Append(" p").Append(i + 1)
                .Append(" = ").Append(sig.SerializerNames[i])
                .AppendLine(".Deserialize(data, ref i, invalid);");
        }
        sb.Append("            ((").Append(actionType).Append(")func)(");
        if (!isClient) sb.Append("clientId, roomId");
        for (int i = 0; i < sig.TypeNames.Length; i++)
        {
            if (!isClient || i > 0) sb.Append(", ");
            sb.Append("p").Append(i + 1);
        }
        sb.AppendLine(");");
        sb.AppendLine("        });");
    }
}

#if UNITY_EDITOR
internal static class RpcCodeGeneratorMenu
{
    [UnityEditor.MenuItem("Ens/Generate Rpc Code")]
    public static void Generate()
    {
        try
        {
            string projectRoot = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
            string pluginRoot = FindPluginRoot(projectRoot);
            string report = RpcCodeGeneratorCore.Generate(projectRoot, pluginRoot);
            UnityEngine.Debug.Log("[ENS] " + report);
        }
        catch (Exception e)
        {
            UnityEngine.Debug.LogError("[ENS] " + e.Message);
            throw;
        }
        UnityEditor.AssetDatabase.Refresh();
    }

    private static string FindPluginRoot(string projectRoot)
    {
        string assets = Path.Combine(projectRoot, "Assets");
        foreach (string dir in Directory.EnumerateDirectories(assets, "*", SearchOption.TopDirectoryOnly))
        {
            if (File.Exists(Path.Combine(dir, "Netcode", "ENS.asmdef"))) return dir;
        }
        throw new DirectoryNotFoundException("找不到包含 Netcode/ENS.asmdef 的插件目录");
    }
}
#endif
