using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine.UIElements;

namespace HeBtcd.EditorSimulator
{
    static class Dispatch
    {
        const BindingFlags Inner = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        static readonly MethodInfo TargetSetter =
            typeof(EventBase).GetProperty("target", Inner)?.GetSetMethod(true);

        static readonly MethodInfo CurrentTargetSetter =
            typeof(EventBase).GetProperty("currentTarget", Inner)?.GetSetMethod(true);

        static readonly FieldInfo CallbackRegistryField =
            typeof(CallbackEventHandler).GetField("m_CallbackRegistry", BindingFlags.Instance | BindingFlags.NonPublic);

        public static void Emit(VisualElement at, EventBase ev)
        {
            if (at == null) throw new ArgumentNullException(nameof(at));
            if (ev == null) throw new ArgumentNullException(nameof(ev));
            if (TargetSetter == null)
                throw new MissingMemberException(typeof(EventBase).FullName, "target");
            if (CurrentTargetSetter == null)
                throw new MissingMemberException(typeof(EventBase).FullName, "currentTarget");
            if (CallbackRegistryField == null)
                throw new MissingFieldException(typeof(CallbackEventHandler).FullName, "m_CallbackRegistry");

            TargetSetter.Invoke(ev, new object[] { at });

            var chain = new List<VisualElement>();
            for (var ve = at; ve != null; ve = ve.parent)
                chain.Add(ve);

            void Pass(IEnumerable<VisualElement> order, bool trickle)
            {
                foreach (var ve in order)
                {
                    if (ev.isPropagationStopped) return;
                    CurrentTargetSetter.Invoke(ev, new object[] { ve });
                    foreach (var functor in Callbacks(ve, trickle))
                    {
                        if (ev.isPropagationStopped) break;
                        var t = functor.GetType();
                        if (!t.IsGenericType || t.GetGenericArguments()[0] != ev.GetType()) continue;
                        var invoke = t.GetMethod("Invoke", Inner);
                        if (invoke == null)
                            throw new MissingMethodException(t.FullName, "Invoke");
                        invoke.Invoke(functor, invoke.GetParameters().Length == 2
                            ? new object[] { ev, trickle ? PropagationPhase.TrickleDown : PropagationPhase.BubbleUp }
                            : new object[] { ev });
                    }
                    if (!trickle && ve == at && !ev.isPropagationStopped &&
                        (ev is DragUpdatedEvent || ev is DragPerformEvent || ev is DragLeaveEvent))
                    {
                        var atTarget = ve.GetType().GetMethod("ExecuteDefaultActionAtTarget", Inner)
                            ?? ve.GetType().GetMethod("HandleEventBubbleUp", Inner);
                        atTarget?.Invoke(ve, new object[] { ev });
                    }

                }
            }

            Pass(Enumerable.Reverse(chain), true);
            Pass(chain, false);
            if (!ev.isPropagationStopped &&
                (ev is DragUpdatedEvent || ev is DragPerformEvent || ev is DragLeaveEvent))
            {
                CurrentTargetSetter.Invoke(ev, new object[] { at });
                var defaultAction = at.GetType().GetMethod("ExecuteDefaultAction", Inner);
                defaultAction?.Invoke(at, new object[] { ev });
            }
        }

        static List<object> Callbacks(VisualElement ve, bool trickle)
        {
            var found = new List<object>();
            var reg = CallbackRegistryField.GetValue(ve);
            if (reg == null) return found;

            foreach (var f in reg.GetType().GetFields(Inner))
            {
                var split = f.Name.Contains("Trickle") ? true
                    : f.Name.Contains("Bubble") ? false
                    : (bool?)null;
                if (split != null && split != trickle) continue;

                var here = new List<object>();
                Collect(f.GetValue(reg), here, 0);
                foreach (var functor in here)
                {
                    if (split == null)
                    {
                        var phase = functor.GetType().GetProperty("phase", Inner)?.GetValue(functor)?.ToString()
                            ?? functor.GetType().GetField("m_Phase", Inner)?.GetValue(functor)?.ToString()
                            ?? string.Empty;
                        if (phase.Contains("Trickle") != trickle) continue;
                    }
                    found.Add(functor);
                }
            }
            return found;
        }

        static void Collect(object o, List<object> into, int depth)
        {
            if (o == null || depth > 4 || o is string || o is Delegate) return;
            var t = o.GetType();
            if (t.IsPrimitive || t.IsEnum) return;
            for (var b = t; b != null; b = b.BaseType)
            {
                if (b.Name == "EventCallbackFunctorBase")
                {
                    if (!into.Contains(o)) into.Add(o);
                    return;
                }
            }
            if (o is IEnumerable items)
            {
                foreach (var x in items) Collect(x, into, depth + 1);
                return;
            }
            foreach (var f in t.GetFields(Inner))
            {
                if (!f.FieldType.IsPrimitive && !f.FieldType.IsEnum)
                    Collect(f.GetValue(o), into, depth + 1);
            }
        }
    }
}
