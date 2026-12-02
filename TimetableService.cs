using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Shared.Models.Profile;

namespace ArkClassIsland;

/// <summary>
/// 临时换课（与 ClassIsland 本地「换课」同一机制）：
/// 先确保当天有临时层（ProfileService.CreateTempClassPlan），再在临时层上对调两节课，
/// 可选同时写回原课表（永久换课）。所有操作走 CI 自己的 Profile/ProfileService，不另存一份数据。
/// </summary>
public static class TimetableService
{
    private sealed record Ctx(IProfileService? Service, Profile Profile);

    private static Ctx? Resolve(IServiceProvider services)
    {
        // DI 里注册的是 IProfileService 接口，具体类型 ClassIsland.Services.ProfileService；
        // 插件只引用 SDK，故用运行时类型反射访问 Profile / CreateTempClassPlan / SaveProfile。
        var ps = services.GetService(typeof(IProfileService)) as IProfileService;
        if (ps == null) return null;
        var t = ps.GetType();
        var profile = t.GetProperty("Profile")?.GetValue(ps) as Profile;
        return profile == null ? null : new Ctx(ps, profile);
    }

    private static DateTime Today(IServiceProvider services)
    {
        var et = services.GetService(typeof(IExactTimeService)) as IExactTimeService;
        return et?.GetCurrentLocalDateTime().Date ?? DateTime.Today;
    }

    private static object? Call(Ctx ctx, string method, params object?[] args)
    {
        try
        {
            // 同名重载（CreateTempClassPlan 有 3/4 参数两版），按参数个数精确匹配
            var m = ctx.Service!.GetType()
                .GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .FirstOrDefault(x => x.Name == method && x.GetParameters().Length == args.Length);
            return m?.Invoke(ctx.Service, args);
        }
        catch { return null; }
    }

    private static void Save(Ctx ctx) => Call(ctx, "SaveProfile");

    /// <summary>当天有效课表（若已有临时层则返回临时层）。</summary>
    private static (ClassPlan plan, Guid? id)? GetTodayPlan(IServiceProvider services, Ctx ctx)
    {
        var ls = services.GetService(typeof(ILessonsService)) as ILessonsService;
        if (ls == null) return null;
        var date = Today(services);
        var plan = ls.GetClassPlanByDate(date, out Guid? id);
        if (plan == null) return null;
        if (id == null)
        {
            // 兜底：按课表名/日期匹配（GetClassPlanByDate 在无预定且未命中触发规则时可能不给 id）
            foreach (var kv in ctx.Profile.ClassPlans)
            {
                if (ReferenceEquals(kv.Value, plan)) { id = kv.Key; break; }
            }
        }
        return (plan, id);
    }

    private static Dictionary<string, object> Describe(IServiceProvider services, Ctx ctx, ClassPlan plan, Guid? id)
    {
        var lessons = new List<object>();
        var items = plan.ValidTimeLayoutItems;
        for (var i = 0; i < plan.Classes.Count; i++)
        {
            var ci = plan.Classes[i];
            var subject = ctx.Profile.Subjects.TryGetValue(ci.SubjectId, out var s) ? s : null;
            string? start = null, end = null;
            var item = ci.CurrentTimeLayoutItem;
            if (item != null)
            {
                start = item.StartTime.ToString(@"hh\:mm");
                end = item.EndTime.ToString(@"hh\:mm");
            }
            else if (i < items.Count)
            {
                start = items[i].StartTime.ToString(@"hh\:mm");
                end = items[i].EndTime.ToString(@"hh\:mm");
            }
            lessons.Add(new
            {
                index = i,
                subject = subject?.Name ?? "",
                teacher = subject?.TeacherName ?? "",
                start,
                end
            });
        }
        return new Dictionary<string, object>
        {
            ["date"] = Today(services).ToString("yyyy-MM-dd"),
            ["name"] = plan.Name,
            ["planId"] = id?.ToString() ?? "",
            ["isOverlay"] = plan.IsOverlay,
            ["lessons"] = lessons,
            ["subjects"] = Subjects(ctx)
        };
    }

    /// <summary>档案里定义的全部课程（供网页端「单课替换」下拉使用）。</summary>
    private static List<object> Subjects(Ctx ctx)
    {
        var list = new List<object>();
        foreach (var kv in ctx.Profile.Subjects.OrderBy(x => x.Value.Name, StringComparer.CurrentCulture))
        {
            list.Add(new { id = kv.Key.ToString(), name = kv.Value.Name, teacher = kv.Value.TeacherName });
        }
        return list;
    }

    /// <summary>单课替换：把当天第 index 节课替换为指定课程（subjectId）；permanent 时同时写回原课表。</summary>
    public static object Replace(IServiceProvider services, int index, string subjectId, bool permanent)
    {
        var ctx = Resolve(services) ?? throw new InvalidOperationException("无法访问 ClassIsland 档案服务");
        var tp = GetTodayPlan(services, ctx) ?? throw new InvalidOperationException("今天没有可用的课表");
        var plan = tp.plan;

        if (!Guid.TryParse(subjectId, out var sid) || !ctx.Profile.Subjects.ContainsKey(sid))
            throw new InvalidOperationException("课程不存在（subjectId 无效）");
        var count = plan.Classes.Count;
        if (index < 0 || index >= count) throw new InvalidOperationException($"课程序号超出范围（共 {count} 节）");

        ClassPlan target = plan;
        if (!plan.IsOverlay)
        {
            if (tp.id == null) throw new InvalidOperationException("今天没有可用的正式课表，无法创建临时层");
            var newId = Call(ctx, "CreateTempClassPlan", tp.id.Value, (Guid?)null, (DateTime?)null) as Guid?;
            if (newId == null || !ctx.Profile.ClassPlans.TryGetValue(newId.Value, out var overlay))
                throw new InvalidOperationException("创建临时层失败");
            target = overlay;
        }

        target.Classes[index].SubjectId = sid;
        target.Classes[index].IsChangedClass = true;
        if (permanent && target.IsOverlay && target.OverlaySourceId is Guid src
            && ctx.Profile.ClassPlans.TryGetValue(src, out var original) && index < original.Classes.Count)
        {
            original.Classes[index].SubjectId = sid;
            original.Classes[index].IsChangedClass = true;
        }

        Save(ctx);
        var res = Describe(services, ctx, target, target.IsOverlay ? null : tp.id);
        res["replaced"] = index;
        res["subjectId"] = sid.ToString();
        res["subject"] = ctx.Profile.Subjects[sid].Name;
        res["permanent"] = permanent;
        res["createdOverlay"] = !plan.IsOverlay;
        return res;
    }

    /// <summary>读取当天课表（含时间、科目、老师、是否临时层）。</summary>
    public static object GetToday(IServiceProvider services)
    {
        var ctx = Resolve(services);
        if (ctx == null) throw new InvalidOperationException("无法访问 ClassIsland 档案服务");
        var tp = GetTodayPlan(services, ctx) ?? throw new InvalidOperationException("今天没有可用的课表");
        return Describe(services, ctx, tp.plan, tp.id);
    }

    /// <summary>对调两节课；permanent=true 时同时写回原课表。</summary>
    public static object Swap(IServiceProvider services, int a, int b, bool permanent)
    {
        var ctx = Resolve(services) ?? throw new InvalidOperationException("无法访问 ClassIsland 档案服务");
        var tp = GetTodayPlan(services, ctx) ?? throw new InvalidOperationException("今天没有可用的课表");
        var plan = tp.plan;

        if (a == b) throw new InvalidOperationException("请选择两节不同的课");
        var count = plan.Classes.Count;
        if (a < 0 || b < 0 || a >= count || b >= count) throw new InvalidOperationException($"课程序号超出范围（共 {count} 节）");

        ClassPlan target = plan;
        if (!plan.IsOverlay)
        {
            if (tp.id == null) throw new InvalidOperationException("今天没有可用的正式课表，无法创建临时层");
            var newId = Call(ctx, "CreateTempClassPlan", tp.id.Value, (Guid?)null, (DateTime?)null) as Guid?;
            if (newId == null || !ctx.Profile.ClassPlans.TryGetValue(newId.Value, out var overlay))
                throw new InvalidOperationException("创建临时层失败");
            target = overlay;
        }

        SwapSubjects(target, a, b);
        if (permanent && target.IsOverlay && target.OverlaySourceId is Guid src
            && ctx.Profile.ClassPlans.TryGetValue(src, out var original))
        {
            SwapSubjects(original, a, b);
        }

        Save(ctx);
        var effective = target;
        var res = Describe(services, ctx, effective, effective.IsOverlay ? null : tp.id);
        res["swapped"] = new[] { a, b };
        res["permanent"] = permanent;
        res["createdOverlay"] = !plan.IsOverlay;
        return res;
    }

    /// <summary>清除今天的临时层，恢复正式课表。</summary>
    public static object Clear(IServiceProvider services)
    {
        var ctx = Resolve(services) ?? throw new InvalidOperationException("无法访问 ClassIsland 档案服务");
        Call(ctx, "ClearTempClassPlan");
        Save(ctx);
        var tp = GetTodayPlan(services, ctx) ?? throw new InvalidOperationException("今天没有可用的课表");
        var res = Describe(services, ctx, tp.plan, tp.id);
        res["cleared"] = true;
        return res;
    }

    private static void SwapSubjects(ClassPlan plan, int a, int b)
    {
        var ca = plan.Classes[a];
        var cb = plan.Classes[b];
        (ca.SubjectId, cb.SubjectId) = (cb.SubjectId, ca.SubjectId);
        ca.IsChangedClass = true;
        cb.IsChangedClass = true;
    }
}
