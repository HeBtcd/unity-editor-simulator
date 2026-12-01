using System;
using System.IO;
using System.Text;
using HeBtcd.EditorSimulator.Core;
using UnityEditor;

namespace HeBtcd.EditorSimulator
{
    public sealed class FileChannel : IDisposable
    {
        readonly Encoding _utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        ChannelCursor _cursor;
        bool _attached;
        bool _disposed;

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

        public void Start()
        {
            ThrowIfDisposed();
            if (_attached) return;
            EditorApplication.update += TickUpdate;
            _attached = true;
        }

        public void Stop()
        {
            if (!_attached) return;
            EditorApplication.update -= TickUpdate;
            _attached = false;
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
                        var response = Session.Execute(eval.Request);
                        AppendOutputLine(ChannelLog.FormatOutLine(eval.Id, response));
                        _cursor = eval.NextCursor;
                        PersistCursor(_cursor);
                        processed++;
                        break;

                    default:
                        throw new InvalidOperationException("Unhandled ChannelLineDisposition: " + eval.Disposition);
                }
            }

            return processed;
        }

        void TickUpdate()
        {
            if (_disposed) return;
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
            var tempPath = CursorPath + ".tmp";
            File.WriteAllText(tempPath, cursor.ToCanonicalJson() + "\n", _utf8NoBom);
            if (File.Exists(CursorPath))
                File.Replace(tempPath, CursorPath, null);
            else
                File.Move(tempPath, CursorPath);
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
