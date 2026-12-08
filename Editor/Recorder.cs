using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using HeBtcd.EditorSimulator.Core;
using UnityEditor;
using UnityEngine;

namespace HeBtcd.EditorSimulator
{
    public sealed class RecordingSummary
    {
        public string Dir { get; }
        public int Ticks { get; }

        public RecordingSummary(string dir, int ticks)
        {
            Dir = dir;
            Ticks = ticks;
        }
    }

    public sealed class FrameCaptureResult
    {
        public FrameFact Frame { get; }
        public WalkGeometry Geometry { get; }

        public FrameCaptureResult(FrameFact frame, WalkGeometry geometry)
        {
            Frame = frame;
            Geometry = geometry;
        }
    }

    public sealed class WalkRecorder
    {
        const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        readonly Encoding _utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        readonly FieldInfo _parentField;
        readonly MethodInfo _repaintNow;
        readonly MethodInfo _grabPixels;
        readonly PropertyInfo _viewPos;
        readonly Type _hierarchyWindowType;
        readonly Type _projectBrowserType;

        string _dir;
        int _tick;

        public WalkRecorder()
        {
            var editorAssembly = typeof(EditorWindow).Assembly;
            _parentField = typeof(EditorWindow).GetField("m_Parent", Flags);
            var guiViewType = editorAssembly.GetType("UnityEditor.GUIView");
            _repaintNow = guiViewType?.GetMethod("RepaintImmediately", Flags);
            _grabPixels = guiViewType?.GetMethod("GrabPixels", Flags);
            _viewPos = guiViewType?.GetProperty("position", Flags);
            _hierarchyWindowType = editorAssembly.GetType("UnityEditor.SceneHierarchyWindow");
            _projectBrowserType = editorAssembly.GetType("UnityEditor.ProjectBrowser");
        }

        public bool Active => _dir != null;
        public string DirectoryPath => _dir;
        public int TickCount => _tick;

        public void Start(string outDir)
        {
            if (string.IsNullOrWhiteSpace(outDir))
                throw new ArgumentException("Recording directory must be non-empty.", nameof(outDir));
            if (Active)
                throw new InvalidOperationException("WalkRecorder is already active.");

            Directory.CreateDirectory(outDir);
            Directory.CreateDirectory(Path.Combine(outDir, "frames"));
            File.WriteAllText(Path.Combine(outDir, "walk.jsonl"), string.Empty, _utf8NoBom);

            _dir = outDir;
            _tick = 0;
        }

        public RecordingSummary Stop()
        {
            if (!Active)
                throw new InvalidOperationException("WalkRecorder is not active.");

            var summary = new RecordingSummary(_dir, _tick);
            _dir = null;
            _tick = 0;
            return summary;
        }

        public FrameCaptureResult SettleLastFrame(EditorWindow window, out int tickIndex)
        {
            if (!Active)
                throw new InvalidOperationException("WalkRecorder is not active.");
            if (_tick <= 0)
                throw new InvalidOperationException("No walk tick has been recorded yet.");
            if (window == null) throw new ArgumentNullException(nameof(window));

            tickIndex = _tick - 1;
            var relFramePath = "frames/" + tickIndex.ToString("D6", CultureInfo.InvariantCulture) + ".png";
            var absFramePath = Path.Combine(_dir, "frames", tickIndex.ToString("D6", CultureInfo.InvariantCulture) + ".png");
            return CaptureFrame(window, absFramePath, relFramePath);
        }

        public WalkGeometry ReadGeometry(EditorWindow window, RectF? targetRect = null)
        {
            if (window == null) throw new ArgumentNullException(nameof(window));
            var parent = GetGuiView(window);
            if (_viewPos == null)
                throw new MissingMemberException("UnityEditor.GUIView", "position");

            var viewPos = (Rect)_viewPos.GetValue(parent, null);
            var winPos = window.position;
            var windowRect = new RectF(winPos.x, winPos.y, winPos.width, winPos.height);
            var viewRect = new RectF(viewPos.x, viewPos.y, viewPos.width, viewPos.height);
            var tabOffsetY = GateMath.ResolveTabOffsetY(viewRect.Height, windowRect.Height);
            var ppp = EditorGUIUtility.pixelsPerPoint;
            if (float.IsNaN(ppp) || float.IsInfinity(ppp) || ppp <= 0f)
                throw new InvalidOperationException("EditorGUIUtility.pixelsPerPoint returned a non-positive or non-finite value.");

            var ext = ReadExternalWindowRects();
            return new WalkGeometry(windowRect, viewRect, tabOffsetY, ppp, targetRect, ext);
        }

        public FrameCaptureResult CaptureFrame(EditorWindow window, string outputPngPath, string reportedFramePath, RectF? targetRect = null)
        {
            if (window == null) throw new ArgumentNullException(nameof(window));
            if (string.IsNullOrWhiteSpace(outputPngPath))
                throw new ArgumentException("Output PNG path must be non-empty.", nameof(outputPngPath));
            if (string.IsNullOrWhiteSpace(reportedFramePath))
                throw new ArgumentException("Reported frame path must be non-empty.", nameof(reportedFramePath));

            var parent = GetGuiView(window);
            if (_grabPixels == null)
                throw new MissingMethodException("UnityEditor.GUIView", "GrabPixels");
            if (_viewPos == null)
                throw new MissingMemberException("UnityEditor.GUIView", "position");

            _repaintNow?.Invoke(parent, null);

            var viewPos = (Rect)_viewPos.GetValue(parent, null);
            var winPos = window.position;
            var windowRect = new RectF(winPos.x, winPos.y, winPos.width, winPos.height);
            var viewRect = new RectF(viewPos.x, viewPos.y, viewPos.width, viewPos.height);
            var tabOffsetY = GateMath.ResolveTabOffsetY(viewRect.Height, windowRect.Height);
            var ppp = EditorGUIUtility.pixelsPerPoint;
            if (float.IsNaN(ppp) || float.IsInfinity(ppp) || ppp <= 0f)
                throw new InvalidOperationException("EditorGUIUtility.pixelsPerPoint returned a non-positive or non-finite value.");

            var pw = Mathf.Max(1, (int)(viewPos.width * ppp));
            var ph = Mathf.Max(1, (int)(viewPos.height * ppp));

            var parentDir = Path.GetDirectoryName(outputPngPath);
            if (!string.IsNullOrEmpty(parentDir))
                Directory.CreateDirectory(parentDir);

            var rt = new RenderTexture(pw, ph, 0);
            try
            {
                _grabPixels.Invoke(parent, new object[] { rt, new Rect(0, 0, pw, ph) });
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(pw, ph, TextureFormat.RGBA32, false);
                try
                {
                    tex.ReadPixels(new Rect(0, 0, pw, ph), 0, 0);
                    var raw = tex.GetPixels32();
                    var flipped = new Color32[raw.Length];
                    for (var y = 0; y < ph; y++)
                        Array.Copy(raw, (ph - 1 - y) * pw, flipped, y * pw, pw);
                    tex.SetPixels32(flipped);
                    tex.Apply();
                    File.WriteAllBytes(outputPngPath, tex.EncodeToPNG());
                }
                finally
                {
                    RenderTexture.active = prev;
                    UnityEngine.Object.DestroyImmediate(tex);
                }
            }
            finally
            {
                rt.Release();
            }

            var frameFact = new FrameFact(reportedFramePath, pw, ph);
            var ext = ReadExternalWindowRects();
            var geometry = new WalkGeometry(windowRect, viewRect, tabOffsetY, ppp, targetRect, ext);
            return new FrameCaptureResult(frameFact, geometry);
        }

        public SimulatorResponse RecordTick(EditorWindow window, SimulatorRequest req, SimulatorResponse response, RectF? targetRect)
        {
            if (!Active)
                throw new InvalidOperationException("WalkRecorder is not active.");
            if (window == null) throw new ArgumentNullException(nameof(window));
            if (req == null) throw new ArgumentNullException(nameof(req));
            if (response == null) throw new ArgumentNullException(nameof(response));

            var tickId = _tick++;
            var relFramePath = "frames/" + tickId.ToString("D6", CultureInfo.InvariantCulture) + ".png";
            var absFramePath = Path.Combine(_dir, "frames", tickId.ToString("D6", CultureInfo.InvariantCulture) + ".png");

            var capture = CaptureFrame(window, absFramePath, relFramePath, targetRect);

            SimulatorResponse stamped;
            if (response is SimulatorResponse.OkResponse ok)
                stamped = ok.WithTick(tickId);
            else if (response is SimulatorResponse.RefusedResponse refused)
                stamped = refused.WithTick(tickId);
            else
                stamped = response;

            var ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var walkTick = new WalkTick(tickId, req.RawJson, stamped.ToJson(), capture.Frame, capture.Geometry, ts);
            File.AppendAllText(Path.Combine(_dir, "walk.jsonl"), walkTick.ToCanonicalJson() + "\n", _utf8NoBom);
            return stamped;
        }

        object GetGuiView(EditorWindow window)
        {
            if (_parentField == null)
                throw new MissingFieldException(typeof(EditorWindow).FullName, "m_Parent");
            var parent = _parentField.GetValue(window);
            if (parent == null)
                throw new InvalidOperationException("EditorWindow has no backing GUIView (m_Parent is null).");
            return parent;
        }

        ExternalWindowRects ReadExternalWindowRects()
        {
            var hierarchy = ReadExternalRect(_hierarchyWindowType);
            var project = ReadExternalRect(_projectBrowserType);
            if (!hierarchy.HasValue && !project.HasValue) return null;
            return new ExternalWindowRects(hierarchy, project);
        }

        static RectF? ReadExternalRect(Type windowType)
        {
            if (windowType == null) return null;
            var target = Resources.FindObjectsOfTypeAll(windowType)?.OfType<EditorWindow>().FirstOrDefault();
            if (target == null) return null;
            var r = target.position;
            var rect = new RectF(r.x, r.y, r.width, r.height);
            return rect.IsFinite ? rect : (RectF?)null;
        }
    }
}
