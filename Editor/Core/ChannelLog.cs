using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace HeBtcd.EditorSimulator.Core
{
    public sealed class ChannelCursor
    {
        public const int CurrentVersion = 1;
        public static readonly ChannelCursor Initial = new ChannelCursor(0L, Array.Empty<string>());

        readonly HashSet<string> _processedSet;

        public long ByteOffset { get; }
        public IReadOnlyList<string> ProcessedIds { get; }

        public ChannelCursor(long byteOffset, IReadOnlyList<string> processedIds)
        {
            if (byteOffset < 0L)
                throw new ArgumentOutOfRangeException(nameof(byteOffset), "byteOffset must be >= 0.");

            ByteOffset = byteOffset;
            var list = new List<string>();
            _processedSet = new HashSet<string>(StringComparer.Ordinal);
            if (processedIds != null)
            {
                for (var i = 0; i < processedIds.Count; i++)
                {
                    var idKey = processedIds[i];
                    if (string.IsNullOrEmpty(idKey))
                        throw new ArgumentException("Processed ID keys must be non-empty.", nameof(processedIds));
                    if (_processedSet.Add(idKey))
                        list.Add(idKey);
                }
            }
            ProcessedIds = list;
        }

        public bool HasProcessedId(string idKey) =>
            !string.IsNullOrEmpty(idKey) && _processedSet.Contains(idKey);

        public ChannelCursor Advance(long newByteOffset, string processedIdKey = null)
        {
            if (newByteOffset < ByteOffset)
                throw new ArgumentOutOfRangeException(nameof(newByteOffset), "Cursor byteOffset cannot move backwards.");
            if (string.IsNullOrEmpty(processedIdKey) || _processedSet.Contains(processedIdKey))
                return new ChannelCursor(newByteOffset, ProcessedIds);

            var next = new List<string>(ProcessedIds.Count + 1);
            for (var i = 0; i < ProcessedIds.Count; i++) next.Add(ProcessedIds[i]);
            next.Add(processedIdKey);
            return new ChannelCursor(newByteOffset, next);
        }

        public JsonValue ToJson()
        {
            var ids = new List<JsonValue>(ProcessedIds.Count);
            for (var i = 0; i < ProcessedIds.Count; i++)
                ids.Add(JsonValue.FromString(ProcessedIds[i]));

            return new JsonObjectBuilder()
                .Set("version", CurrentVersion)
                .Set("byteOffset", ByteOffset)
                .Set("processedIds", JsonValue.FromArray(ids))
                .Build();
        }

        public string ToCanonicalJson() => CanonicalJson.Write(ToJson());

        public static ParseResult<ChannelCursor> Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return ParseResult<ChannelCursor>.Fail("empty_cursor", "", "Cursor JSON cannot be empty.");

            if (!CanonicalJson.TryParse(json, out var root, out var jsonErr))
                return ParseResult<ChannelCursor>.Fail(jsonErr.Code, "", jsonErr.Message);

            if (root.Kind != JsonKind.Object)
                return ParseResult<ChannelCursor>.Fail("invalid_cursor", "", "Cursor must be a JSON object.");

            var obj = root.ObjectValue;
            foreach (var key in obj.Keys)
            {
                if (key != "version" && key != "byteOffset" && key != "processedIds")
                    return ParseResult<ChannelCursor>.Fail("unknown_field", "/" + key, "Unknown cursor field '" + key + "'.");
            }

            if (!obj.TryGetValue("version", out var verVal) || !verVal.TryGetInt32(out var ver) || ver != CurrentVersion)
                return ParseResult<ChannelCursor>.Fail("invalid_version", "/version", "Cursor version must be " + CurrentVersion + ".");

            if (!obj.TryGetValue("byteOffset", out var offVal) || !offVal.TryGetInt64(out var byteOffset) || byteOffset < 0L)
                return ParseResult<ChannelCursor>.Fail("invalid_byte_offset", "/byteOffset", "Cursor byteOffset must be a non-negative integer.");

            if (!obj.TryGetValue("processedIds", out var idsVal) || idsVal.Kind != JsonKind.Array)
                return ParseResult<ChannelCursor>.Fail("invalid_processed_ids", "/processedIds", "Cursor processedIds must be an array of non-empty strings.");

            var arr = idsVal.ArrayValue;
            var ids = new string[arr.Count];
            for (var i = 0; i < arr.Count; i++)
            {
                if (arr[i].Kind != JsonKind.String || arr[i].StringValue.Length == 0)
                    return ParseResult<ChannelCursor>.Fail("invalid_processed_id", "/processedIds/" + i, "Each processedId must be a non-empty string.");
                ids[i] = arr[i].StringValue;
            }

            return ParseResult<ChannelCursor>.Ok(new ChannelCursor(byteOffset, ids));
        }
    }

    public sealed class FramedLine
    {
        public long StartOffset { get; }
        public long EndOffset { get; }
        public string RawLine { get; }

        public FramedLine(long startOffset, long endOffset, string rawLine)
        {
            StartOffset = startOffset;
            EndOffset = endOffset;
            RawLine = rawLine ?? string.Empty;
        }
    }

    public sealed class FrameBatch
    {
        public IReadOnlyList<FramedLine> Lines { get; }
        public long NextByteOffset { get; }
        public bool HasIncompleteTrailingBytes { get; }

        public FrameBatch(IReadOnlyList<FramedLine> lines, long nextByteOffset, bool hasIncompleteTrailingBytes)
        {
            Lines = lines ?? Array.Empty<FramedLine>();
            NextByteOffset = nextByteOffset;
            HasIncompleteTrailingBytes = hasIncompleteTrailingBytes;
        }
    }

    public sealed class FrameResult
    {
        public bool IsOk { get; }
        public FrameBatch Batch { get; }
        public string ErrorCode { get; }
        public string ErrorMessage { get; }

        FrameResult(bool isOk, FrameBatch batch, string errorCode, string errorMessage)
        {
            IsOk = isOk;
            Batch = batch;
            ErrorCode = errorCode;
            ErrorMessage = errorMessage;
        }

        public static FrameResult Ok(FrameBatch batch) => new FrameResult(true, batch, null, null);
        public static FrameResult Fail(string code, string message) => new FrameResult(false, null, code, message);
    }

    public enum ChannelLineDisposition
    {
        Dispatch,
        DuplicateIgnored,
        EmptyLine,
        ParseError
    }

    public sealed class ChannelLineEvaluation
    {
        public ChannelLineDisposition Disposition { get; }
        public JsonValue Id { get; }
        public string IdKey { get; }
        public SimulatorRequest Request { get; }
        public SimulatorResponse.ParseErrorResponse ErrorResponse { get; }
        public ChannelCursor NextCursor { get; }

        ChannelLineEvaluation(
            ChannelLineDisposition disposition,
            JsonValue id,
            string idKey,
            SimulatorRequest request,
            SimulatorResponse.ParseErrorResponse errorResponse,
            ChannelCursor nextCursor)
        {
            Disposition = disposition;
            Id = id;
            IdKey = idKey;
            Request = request;
            ErrorResponse = errorResponse;
            NextCursor = nextCursor;
        }

        public static ChannelLineEvaluation Empty(ChannelCursor nextCursor) =>
            new ChannelLineEvaluation(ChannelLineDisposition.EmptyLine, null, null, null, null, nextCursor);

        public static ChannelLineEvaluation Duplicate(JsonValue id, string idKey, ChannelCursor nextCursor) =>
            new ChannelLineEvaluation(ChannelLineDisposition.DuplicateIgnored, id, idKey, null, null, nextCursor);

        public static ChannelLineEvaluation Dispatch(JsonValue id, string idKey, SimulatorRequest request, ChannelCursor nextCursor) =>
            new ChannelLineEvaluation(ChannelLineDisposition.Dispatch, id, idKey, request, null, nextCursor);

        public static ChannelLineEvaluation ParseError(JsonValue id, string idKey, SimulatorResponse.ParseErrorResponse errorResponse, ChannelCursor nextCursor) =>
            new ChannelLineEvaluation(ChannelLineDisposition.ParseError, id, idKey, null, errorResponse, nextCursor);
    }

    public static class ChannelLog
    {
        static readonly Encoding StrictUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

        public static string CanonicalIdKey(JsonValue id)
        {
            if (id == null) return null;
            if (id.Kind == JsonKind.String && id.StringValue.Length > 0)
                return "s:" + id.StringValue;
            if (id.Kind == JsonKind.Number && id.IsIntegral)
                return "n:" + id.IntegralValue.ToString(CultureInfo.InvariantCulture);
            return null;
        }

        public static FrameResult FrameCompleteLines(byte[] fileBytes, long fromByteOffset)
        {
            if (fileBytes == null) throw new ArgumentNullException(nameof(fileBytes));
            if (fromByteOffset < 0L)
                return FrameResult.Fail("invalid_byte_offset", "Cursor byteOffset cannot be negative.");
            if (fromByteOffset > fileBytes.Length)
                return FrameResult.Fail("cursor_beyond_eof",
                    "Cursor byteOffset (" + fromByteOffset + ") exceeds input length (" + fileBytes.Length + ").");

            var lines = new List<FramedLine>();
            var lineStart = (int)fromByteOffset;
            var pos = lineStart;

            while (pos < fileBytes.Length)
            {
                if (fileBytes[pos] == (byte)'\n')
                {
                    var lineEnd = pos;
                    if (lineEnd > lineStart && fileBytes[lineEnd - 1] == (byte)'\r')
                        lineEnd--;

                    string decoded;
                    try
                    {
                        decoded = StrictUtf8.GetString(fileBytes, lineStart, lineEnd - lineStart);
                    }
                    catch (DecoderFallbackException ex)
                    {
                        return FrameResult.Fail("invalid_utf8",
                            "Invalid UTF-8 bytes in line starting at byte offset " + lineStart + ": " + ex.Message);
                    }

                    var nextStart = pos + 1;
                    lines.Add(new FramedLine(lineStart, nextStart, decoded));
                    lineStart = nextStart;
                }
                pos++;
            }

            var hasTrailing = lineStart < fileBytes.Length;
            return FrameResult.Ok(new FrameBatch(lines, lineStart, hasTrailing));
        }

        public static ChannelLineEvaluation EvaluateLine(FramedLine line, ChannelCursor cursor)
        {
            if (line == null) throw new ArgumentNullException(nameof(line));
            if (cursor == null) throw new ArgumentNullException(nameof(cursor));

            var trimmed = line.RawLine.Trim();
            if (trimmed.Length == 0)
                return ChannelLineEvaluation.Empty(cursor.Advance(line.EndOffset));

            if (!CanonicalJson.TryParse(trimmed, out var root, out var jsonErr))
            {
                return ChannelLineEvaluation.ParseError(
                    null,
                    null,
                    SimulatorResponse.ParseError(jsonErr.Code, "", jsonErr.Message),
                    cursor.Advance(line.EndOffset));
            }

            if (root.Kind != JsonKind.Object)
            {
                return ChannelLineEvaluation.ParseError(
                    null,
                    null,
                    SimulatorResponse.ParseError("invalid_type", "", "Channel request line must be a JSON object."),
                    cursor.Advance(line.EndOffset));
            }

            if (!root.TryGetProperty("id", out var idVal) || !Protocol.IsValidRequestId(idVal))
            {
                return ChannelLineEvaluation.ParseError(
                    null,
                    null,
                    SimulatorResponse.ParseError("missing_or_invalid_id", "/id", "Channel request line requires a valid 'id' (non-empty string or integer)."),
                    cursor.Advance(line.EndOffset));
            }

            var idKey = CanonicalIdKey(idVal);
            if (cursor.HasProcessedId(idKey))
                return ChannelLineEvaluation.Duplicate(idVal, idKey, cursor.Advance(line.EndOffset));

            var parsed = Protocol.ParseRequest(root);
            if (!parsed.IsOk)
            {
                return ChannelLineEvaluation.ParseError(
                    idVal,
                    idKey,
                    parsed.ToParseErrorResponse(),
                    cursor.Advance(line.EndOffset, idKey));
            }

            return ChannelLineEvaluation.Dispatch(
                idVal,
                idKey,
                parsed.Value,
                cursor.Advance(line.EndOffset, idKey));
        }

        public static string FormatOutLine(JsonValue id, SimulatorResponse response)
        {
            if (response == null) throw new ArgumentNullException(nameof(response));
            var envelope = new JsonObjectBuilder()
                .Set("id", id ?? JsonValue.Null)
                .Set("result", response.ToJson())
                .Build();
            return CanonicalJson.Write(envelope);
        }
    }
}
