using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

/// <summary>
/// <see cref="CheatAttribute"/>·<see cref="CheatInfoAttribute"/>가 붙은 메서드 목록. 처음 부를 때 한 번 훑는다.
/// 에디터 창(<c>CheatWindow</c>)과 나중의 게임 안 콘솔이 같이 쓴다 — 그래서 런타임 쪽에 있다.
/// </summary>
public static class CheatRegistry
{
    public sealed class Entry
    {
        public MethodInfo method;
        public CheatAttribute attribute;
        public ParameterInfo[] parameters;
        public string Id => $"{method.DeclaringType?.FullName}.{method.Name}";
    }

    public sealed class Info
    {
        public MethodInfo method;
        public CheatInfoAttribute attribute;
    }

    public sealed class Category
    {
        public string name;
        public readonly List<Entry> cheats = new();
        public readonly List<Info> infos = new();
    }

    private static readonly Type[] Supported = { typeof(int), typeof(float), typeof(double), typeof(bool), typeof(string) };

    private static List<Category> s_categories;

    public static IReadOnlyList<Category> Categories => s_categories ??= Scan();

    /// <summary>다시 훑는다(코드가 바뀐 뒤 에디터 창).</summary>
    public static void Invalidate() => s_categories = null;

    public static bool IsSupported(Type type) => Array.IndexOf(Supported, type) >= 0;

    /// <summary>실행한다. 예외는 로그로 — 치트 하나가 창을 죽이지 않게.</summary>
    public static void Invoke(Entry entry, object[] args)
    {
        try { entry.method.Invoke(null, args); }
        catch (TargetInvocationException e) { Debug.LogException(e.InnerException ?? e); }
        catch (Exception e) { Debug.LogException(e); }
    }

    public static string Read(Info info)
    {
        try { return info.method.Invoke(null, null) as string; }
        catch (Exception e) { return $"<읽기 실패: {(e.InnerException ?? e).Message}>"; }
    }

    private static List<Category> Scan()
    {
        Dictionary<string, Category> map = new();
        const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // 이 어셈블리(게임 코드)만 — 엔진·패키지 전부를 훑으면 느리다.
        foreach (Type type in typeof(CheatRegistry).Assembly.GetTypes())
        {
            foreach (MethodInfo method in type.GetMethods(flags))
            {
                CheatAttribute cheat = method.GetCustomAttribute<CheatAttribute>();
                if (cheat != null)
                {
                    ParameterInfo[] parameters = method.GetParameters();
                    if (parameters.Any(p => !IsSupported(p.ParameterType)))
                    {
                        Debug.LogWarning($"[Cheat] {type.Name}.{method.Name} — 인자는 int·float·double·bool·string만 된다.");
                        continue;
                    }

                    Get(map, cheat.Category).cheats.Add(new Entry { method = method, attribute = cheat, parameters = parameters });
                }

                CheatInfoAttribute info = method.GetCustomAttribute<CheatInfoAttribute>();
                if (info != null && method.ReturnType == typeof(string) && method.GetParameters().Length == 0)
                    Get(map, info.Category).infos.Add(new Info { method = method, attribute = info });
            }
        }

        List<Category> list = map.Values.OrderBy(c => c.name).ToList();
        foreach (Category c in list)
        {
            c.cheats.Sort((a, b) => a.attribute.Order != b.attribute.Order ? a.attribute.Order.CompareTo(b.attribute.Order) : string.CompareOrdinal(a.attribute.Label, b.attribute.Label));
            c.infos.Sort((a, b) => a.attribute.Order.CompareTo(b.attribute.Order));
        }

        return list;
    }

    private static Category Get(Dictionary<string, Category> map, string name)
    {
        name = string.IsNullOrEmpty(name) ? "기타" : name;
        if (!map.TryGetValue(name, out Category c)) map[name] = c = new Category { name = name };
        return c;
    }
}
