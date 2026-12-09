using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using HeBtcd.EditorSimulator.Core;
using UnityEditor;
using UnityEngine;

namespace HeBtcd.EditorSimulator
{
    public sealed class FileChannel : IDisposable
    {
        struct LogEntry
        {
            public long Seq;
            public LogType Type;
            public string Message;
        }

        sealed class WatchTracker
        {
            public string Name;
            public bool Found;
            public bool PrevVisible;
            public bool HasFirstRect;
            public RectF FirstVisibleRect;
            public RectF PrevRect;
            public int SeenVisibleFrames;
            public double VisibleMs;
            public int Transitions;
            public float MaxPosShiftPx;
            public RectF LastRect;
        }

        sealed class WatchDataTracker
        {
            public string Name;
            public bool Found;
            public string PrevJson;
            public JsonValue LastValue = JsonValue.Null;
            public readonly HashSet<string> SeenValues = new HashSet<string>(StringComparer.Ordinal);
            public int Changes;
            public int Bounces;
        }

        sealed class ActiveSettle
        {
            readonly FileChannel _channel;
            readonly SettleRequest _req;
            readonly JsonValue _id;
            readonly ChannelCursor _nextCursor;
            readonly long _startTick;
            long _prevTick;
            long _lastCheckedLogSeq;
            readonly List<double> _dtSamples = new List<double>();
            readonly List<WatchTracker> _watches;
            readonly List<WatchDataTracker> _watchData;
            int _frames;
            int _hitchCount;
            int _consecutiveQuiet;
            double _maxFrameDtMs;
            readonly List<string> _errors = new List<string>();
            readonly List<string> _warnings = new List<string>();
            int _errorCount;
            int _warningCount;

            public ActiveSettle(FileChannel channel, SettleRequest req, JsonValue id, ChannelCursor nextCursor, long logWatermark)
            {
                _channel = channel;
                _req = req;
                _id = id;
                _nextCursor = nextCursor;
                _lastCheckedLogSeq = logWatermark;
                _startTick = Stopwatch.GetTimestamp();
                _prevTick = _startTick;

                _watches = new List<WatchTracker>(req.Watch.Count);
                for (var i = 0; i < req.Watch.Count; i++)
                {
                    var name = req.Watch[i];
                    var found = channel.Session.TrySampleWatchElement(name, out var vis, out var rect);
                    var wt = new WatchTracker
                    {
                        Name = name,
                        Found = found,
                        PrevVisible = vis,
                        HasFirstRect = found && vis,
                        FirstVisibleRect = rect,
                        PrevRect = rect,
                        SeenVisibleFrames = vis ? 1 : 0,
                        LastRect = rect,
                    };
                    _watches.Add(wt);
                }

                _watchData = new List<WatchDataTracker>(req.WatchData.Count);
                for (var i = 0; i < req.WatchData.Count; i++)
                {
                    var name = req.WatchData[i];
                    var found = channel.Session.TrySampleWatchData(name, out var canon, out var val);
                    var wd = new WatchDataTracker
                    {
                        Name = name,
                        Found = found,
                        PrevJson = canon,
                        LastValue = val,
                    };
                    wd.SeenValues.Add(canon);
                    _watchData.Add(wd);
                }

                DrainLogs(out _);
            }

            public JsonValue Id => _id;
            public ChannelCursor NextCursor => _nextCursor;
            public long LastCheckedLogSeq => _lastCheckedLogSeq;

            bool DrainLogs(out bool hadNewErrors)
            {
                hadNewErrors = false;
                var any = false;
                var entries = _channel.SnapshotLogsAfter(_lastCheckedLogSeq);
                for (var i = 0; i < entries.Count; i++)
                {
                    var e = entries[i];
                    if (e.Seq > _lastCheckedLogSeq) _lastCheckedLogSeq = e.Seq;
                    any = true;
                    if (e.Type == LogType.Error || e.Type == LogType.Exception || e.Type == LogType.Assert)
                    {
                        hadNewErrors = true;
                        _errorCount++;
                        if (_errors.Count < 16) _errors.Add(e.Message);
                    }
                    else if (e.Type == LogType.Warning)
                    {
                        _warningCount++;
                        if (_warnings.Count < 16) _warnings.Add(e.Message);
                    }
                }
                return any;
            }

            public bool StepAndCheckComplete(out SimulatorResponse response)
            {
                var now = Stopwatch.GetTimestamp();
                var dtMs = (now - _prevTick) * 1000.0 / Stopwatch.Frequency;
                _prevTick = now;
                _frames++;
                _dtSamples.Add(dtMs);
                if (dtMs > _maxFrameDtMs) _maxFrameDtMs = dtMs;
                if (dtMs > _req.HitchThresholdMs) _hitchCount++;

                var quietThisTick = true;
                for (var i = 0; i < _watches.Count; i++)
                {
                    var wt = _watches[i];
                    var found = _channel.Session.TrySampleWatchElement(wt.Name, out var vis, out var rect);
                    wt.Found |= found;
                    wt.LastRect = rect;
                    if (vis != wt.PrevVisible)
                    {
                        wt.Transitions++;
                        quietThisTick = false;
                    }
                    if (vis)
                    {
                        wt.SeenVisibleFrames++;
                        wt.VisibleMs += dtMs;
                        if (!wt.HasFirstRect)
                        {
                            wt.HasFirstRect = true;
                            wt.FirstVisibleRect = rect;
                        }
                        else
                        {
                            var dx = Math.Abs(rect.X - wt.FirstVisibleRect.X);
                            var dy = Math.Abs(rect.Y - wt.FirstVisibleRect.Y);
                            var pos = Math.Max(dx, dy);
                            if (pos > wt.MaxPosShiftPx) wt.MaxPosShiftPx = pos;
                        }
                        if (wt.PrevVisible)
                        {
                            var stepShift = Math.Max(Math.Abs(rect.X - wt.PrevRect.X), Math.Abs(rect.Y - wt.PrevRect.Y));
                            if (stepShift > 0.5f) quietThisTick = false;
                        }
                    }
                    wt.PrevVisible = vis;
                    wt.PrevRect = rect;
                }

                for (var i = 0; i < _watchData.Count; i++)
                {
                    var wd = _watchData[i];
                    var found = _channel.Session.TrySampleWatchData(wd.Name, out var canon, out var val);
                    wd.Found |= found;
                    wd.LastValue = val;
                    if (!string.Equals(canon, wd.PrevJson, StringComparison.Ordinal))
                    {
                        wd.Changes++;
                        if (wd.SeenValues.Contains(canon)) wd.Bounces++;
                        else wd.SeenValues.Add(canon);
                        wd.PrevJson = canon;
                        quietThisTick = false;
                    }
                }

                DrainLogs(out var hadNewErrors);
                if (hadNewErrors) quietThisTick = false;

                if (quietThisTick) _consecutiveQuiet++;
                else _consecutiveQuiet = 0;

                var elapsedMs = (now - _startTick) * 1000.0 / Stopwatch.Frequency;
                var timedOut = elapsedMs >= _req.TimeoutMs;
                var settled = elapsedMs >= _req.MinMs && _consecutiveQuiet >= _req.QuietFrames;
                if (!settled && !timedOut)
                {
                    response = null;
                    return false;
                }

                double p95Dt = 0.0;
                if (_dtSamples.Count > 0)
                {
                    _dtSamples.Sort();
                    var idx = (int)Math.Ceiling(0.95 * _dtSamples.Count) - 1;
                    if (idx < 0) idx = 0;
                    if (idx >= _dtSamples.Count) idx = _dtSamples.Count - 1;
                    p95Dt = _dtSamples[idx];
                }

                var watchedObj = new JsonObjectBuilder();
                for (var i = 0; i < _watches.Count; i++)
                {
                    var wt = _watches[i];
                    watchedObj.Set(wt.Name, new JsonObjectBuilder()
                        .Set("found", wt.Found)
                        .Set("seenVisibleFrames", wt.SeenVisibleFrames)
                        .Set("visibleMs", Math.Round(wt.VisibleMs, 3))
                        .Set("transitions", wt.Transitions)
                        .Set("maxPosShiftPx", Math.Round(wt.MaxPosShiftPx, 2))
                        .Set("currentlyVisible", wt.PrevVisible)
                        .Set("rect", wt.Found ? wt.LastRect.ToJson() : JsonValue.Null)
                        .Build());
                }

                var watchedDataObj = new JsonObjectBuilder();
                for (var i = 0; i < _watchData.Count; i++)
                {
                    var wd = _watchData[i];
                    watchedDataObj.Set(wd.Name, new JsonObjectBuilder()
                        .Set("found", wd.Found)
                        .Set("changes", wd.Changes)
                        .Set("bounces", wd.Bounces)
                        .Set("final", wd.LastValue)
                        .Build());
                }

                var errArr = new JsonValue[_errors.Count];
                for (var i = 0; i < _errors.Count; i++) errArr[i] = JsonValue.FromString(_errors[i]);
                var warnArr = new JsonValue[_warnings.Count];
                for (var i = 0; i < _warnings.Count; i++) warnArr[i] = JsonValue.FromString(_warnings[i]);

                var data = new JsonObjectBuilder()
                    .Set("frames", _frames)
                    .Set("elapsedMs", Math.Round(elapsedMs, 3))
                    .Set("maxFrameDtMs", Math.Round(_maxFrameDtMs, 3))
                    .Set("p95FrameDtMs", Math.Round(p95Dt, 3))
                    .Set("hitchCount", _hitchCount)
                    .Set("timedOut", !settled && timedOut)
                    .Set("errorCount", _errorCount)
                    .Set("warningCount", _warningCount)
                    .Set("errors", JsonValue.FromArray(errArr))
                    .Set("warnings", JsonValue.FromArray(warnArr))
                    .Set("watched", watchedObj.Build())
                    .Set("watchedData", watchedDataObj.Build())
                    .BuildDictionary();

                response = SimulatorResponse.Ok(data, _channel.Session.ReadSessionState())
                    .WithElapsedMs(elapsedMs);
                return true;
            }
        }

        readonly Encoding _utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        readonly object _logLock = new object();
        readonly List<LogEntry> _logs = new List<LogEntry>(256);
        long _logSeq;
        long _logWatermark;
        ChannelCursor _cursor;
        ActiveSettle _activeSettle;
        bool _attached;
        bool _disposed;
        bool _exiting;

        public EditorSimulatorSession Session { get; }
        public string DirectoryPath { get; }
        public string InputPath { get; }
        public string OutputPath { get; }
        public string CursorPath { get; }
        public bool IsAttached => _attached;
        public ChannelCursor Cursor => _cursor;

        public FileChannel(EditorSimulatorSession session, string dir)
        {
            Session = session ?? throw new ArgumentNullException(nameof(session));
            if (string.IsNullOrWhiteSpace(dir))
                throw new ArgumentException("Channel directory must be explicitly provided and non-empty.", nameof(dir));

            DirectoryPath = dir;
            InputPath = Path.Combine(DirectoryPath, "in.jsonl");
            OutputPath = Path.Combine(DirectoryPath, "out.jsonl");
            CursorPath = Path.Combine(DirectoryPath, "cursor.json");

            Directory.CreateDirectory(DirectoryPath);
            _cursor = LoadOrInitializeCursor(CursorPath);
        }

        public static string ProjectDirectory(string channelName)
        {
            if (string.IsNullOrWhiteSpace(channelName))
                throw new ArgumentException("Channel name must be non-empty.", nameof(channelName));
            var trimmed = channelName.Trim();
            if (trimmed.IndexOfAny(new[] { '/', '\\', ':' }) >= 0 || trimmed.Contains(".."))
                throw new ArgumentException("Channel name must stay within the project Library directory.", nameof(channelName));
            return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Library", "EditorSimulator", trimmed));
        }

        public static FileChannel ForProject(EditorSimulatorSession session, string channelName) =>
            new FileChannel(session, ProjectDirectory(channelName));

        public void Start()
        {
            ThrowIfDisposed();
            if (_attached) return;
            lock (_logLock) { _logWatermark = _logSeq; }
            Application.logMessageReceivedThreaded -= OnLogMessage;
            Application.logMessageReceivedThreaded += OnLogMessage;
            EditorApplication.update += TickUpdate;
            _attached = true;
        }

        public void Stop()
        {
            if (!_attached) return;
            Application.logMessageReceivedThreaded -= OnLogMessage;
            EditorApplication.update -= TickUpdate;
            _attached = false;
        }

        void OnLogMessage(string condition, string stackTrace, LogType type)
        {
            lock (_logLock)
            {
                _logSeq++;
                if (_logs.Count >= 256) _logs.RemoveAt(0);
                _logs.Add(new LogEntry
                {
                    Seq = _logSeq,
                    Type = type,
                    Message = condition ?? string.Empty,
                });
            }
        }

        List<LogEntry> SnapshotLogsAfter(long seq)
        {
            var outList = new List<LogEntry>();
            lock (_logLock)
            {
                for (var i = 0; i < _logs.Count; i++)
                {
                    if (_logs[i].Seq > seq) outList.Add(_logs[i]);
                }
            }
            return outList;
        }

        long CurrentLogSeq
        {
            get { lock (_logLock) return _logSeq; }
        }

        public void Dispose()
        {
            if (_disposed) return;
            Stop();
            _disposed = true;
        }

        public int PollOnce()
        {
            ThrowIfDisposed();
            if (_exiting || _activeSettle != null) return 0;
            if (!File.Exists(InputPath)) return 0;

            var bytes = ReadAllBytesShared(InputPath);
            var framed = ChannelLog.FrameCompleteLines(bytes, _cursor.ByteOffset);
            if (!framed.IsOk)
                throw new InvalidDataException("Channel framing error (" + framed.ErrorCode + "): " + framed.ErrorMessage);

            var processed = 0;
            var lines = framed.Batch.Lines;
            for (var i = 0; i < lines.Count; i++)
            {
                var eval = ChannelLog.EvaluateLine(lines[i], _cursor);
                switch (eval.Disposition)
                {
                    case ChannelLineDisposition.EmptyLine:
                    case ChannelLineDisposition.DuplicateIgnored:
                        _cursor = eval.NextCursor;
                        PersistCursor(_cursor);
                        break;

                    case ChannelLineDisposition.ParseError:
                        AppendOutputLine(ChannelLog.FormatOutLine(eval.Id, eval.ErrorResponse));
                        _cursor = eval.NextCursor;
                        PersistCursor(_cursor);
                        processed++;
                        break;

                    case ChannelLineDisposition.Dispatch:
                        if (eval.Request is SettleRequest settleReq)
                        {
                            _activeSettle = new ActiveSettle(this, settleReq, eval.Id, eval.NextCursor, _logWatermark);
                            return processed;
                        }
                        if (Protocol.IsRecordedOp(eval.Request.Op))
                            _logWatermark = CurrentLogSeq;

                        var response = Session.Execute(eval.Request);
                        AppendOutputLine(ChannelLog.FormatOutLine(eval.Id, response));
                        _cursor = eval.NextCursor;
                        PersistCursor(_cursor);
                        processed++;

                        if (eval.Request is LifecycleRequest lcReq && lcReq.Action == LifecycleAction.Exit && response.IsOk)
                        {
                            _exiting = true;
                            Stop();
                            EditorApplication.delayCall += () => EditorApplication.Exit(0);
                            return processed;
                        }
                        break;

                    default:
                        throw new InvalidOperationException("Unhandled ChannelLineDisposition: " + eval.Disposition);
                }
            }

            return processed;
        }

        void TickUpdate()
        {
            if (_disposed || _exiting) return;
            if (_activeSettle != null)
            {
                if (_activeSettle.StepAndCheckComplete(out var settleResp))
                {
                    var finished = _activeSettle;
                    _activeSettle = null;
                    _logWatermark = finished.LastCheckedLogSeq;
                    AppendOutputLine(ChannelLog.FormatOutLine(finished.Id, settleResp));
                    _cursor = finished.NextCursor;
                    PersistCursor(_cursor);
                }
                return;
            }
            PollOnce();
        }

        void AppendOutputLine(string line)
        {
            using (var stream = new FileStream(OutputPath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
            using (var writer = new StreamWriter(stream, _utf8NoBom))
            {
                writer.Write(line);
                writer.Write('\n');
                writer.Flush();
            }
        }

        void PersistCursor(ChannelCursor cursor)
        {
            var payload = cursor.ToCanonicalJson() + "\n";
            var tempPath = CursorPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllText(tempPath, payload, _utf8NoBom);
            try
            {
                for (var attempt = 0; attempt < 4; attempt++)
                {
                    try
                    {
                        if (File.Exists(CursorPath))
                            File.Replace(tempPath, CursorPath, null);
                        else
                            File.Move(tempPath, CursorPath);
                        return;
                    }
                    catch (IOException) when (attempt < 3)
                    {
                        System.Threading.Thread.Sleep(5);
                    }
                }
                File.Copy(tempPath, CursorPath, overwrite: true);
            }
            finally
            {
                if (File.Exists(tempPath))
                    try { File.Delete(tempPath); } catch (IOException) { }
            }
        }

        static ChannelCursor LoadOrInitializeCursor(string cursorPath)
        {
            if (!File.Exists(cursorPath))
                return ChannelCursor.Initial;

            var text = File.ReadAllText(cursorPath, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true));
            var parsed = ChannelCursor.Parse(text);
            if (!parsed.IsOk)
                throw new InvalidDataException("Invalid cursor file '" + cursorPath + "' (" + parsed.ErrorCode + "): " + parsed.ErrorMessage);
            return parsed.Value;
        }

        static byte[] ReadAllBytesShared(string path)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var ms = new MemoryStream())
            {
                stream.CopyTo(ms);
                return ms.ToArray();
            }
        }

        void ThrowIfDisposed()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(FileChannel));
        }
    }
}
