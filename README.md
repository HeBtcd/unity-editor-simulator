# unity-editor-simulator

Unity package `com.hebtcd.editor-simulator` (Unity 2022.3) for driving one live `EditorWindow` UI Toolkit tree from code or through files. It exposes the tree as data and injects pointer, keyboard, menu, and drag gestures into the real editor UI; gestures are not sandboxed, so their application effects are real.

## Architectural shape

`Editor/Core/` is the Unity-independent core. `CanonicalJson.cs` implements a strict JSON parser/writer with sorted object keys, duplicate-key rejection, finite-number enforcement, and deterministic output. `Model.cs` defines geometry values (`Vec2F`, `RectF`), dotted child-index element addresses, input modifier flags, session state, refusal facts, element facts, recorder facts, and the four response shapes: `ok`, `refused`, `parse_error`, and `runtime_error`.

`Protocol.cs` is the strict request boundary. It recognizes 16 operations: `find`, `items`, `scroll`, `pick`, `select`, `carry`, `event`, `menu`, `hierarchy`, `project`, `release`, `repaint`, `record.start`, `record.settle`, `record.stop`, and `snapshot`. Every operation has a closed field set; unknown fields, bad types, invalid dotted addresses, conflicting `point`/`localPoint`, negative indexes, out-of-range buttons, and zero wheel deltas are parse errors. Event types are `click`, `down`, `up`, `key`, `text`, `wheel`, `hover`, `move`, `dragupdated`, and `dragperform`.

`GateMath.cs` contains pure legality mathematics. Visibility is decided from panel attachment, display/visibility/opacity across the ancestor chain, clipping intersections, enabled state, and either the visible center or an explicitly requested point. Hit testing then rejects absent hits as `outside`, hits outside the target subtree as `covered`, and keyboard/text input without focus as `unfocused`. Session rules classify requests as drag-family or pointer-family and require `release` before switching away from an incompatible active drag, pointer-capture, or IMGUI hot-control session.

A copyable bootstrap and smoke-test example lives in `Samples~/DrivableWindow/`. New simulator-driven extensions should start there: use UI Toolkit, give interactive elements stable unique names, attach one `FileChannel` per window, and prove the result with the sample tests rather than relying only on documentation.

## Request execution

`Editor/Simulator.cs` binds an `EditorSimulatorSession` to one `EditorWindow`. `Run(json)` parses and executes one request; `Execute(request)` performs a session precheck, dispatches the typed request, optionally records it, catches reflection/runtime exceptions, and returns a canonical response object rather than throwing across the protocol boundary.

Element addresses are dot-separated child indexes under `rootVisualElement`; the empty string is the root. `find` queries class, type name, element name, and user/carried data below an optional `under` address, returning `ElementFact` records with address, class list, world bounds, visibility/style/enabled/focus facts, text, tooltip, binding path, value, data, and drag payloads. `items` reads a `BaseVerticalCollectionView` item source; `scroll` calls `ScrollToItem`; `pick` resolves a realized row and clicks it.

Normal pointer events are synthesized as pooled UI Toolkit events and sent with `VisualElement.SendEvent`. Keyboard events go to the focused element; mouse down/up additionally update the internal pointer-device button state by reflection. IMGUI containers receive a parallel legacy `Event` through the private backing `GUIView.SendEvent`, with Y adjusted by the tab offset. Drag updated/perform events use `Dispatch.Emit`, which reconstructs trickle-down then bubble-up propagation by reflecting private event target setters and callback registries.

`carry` prepares Unity `DragAndDrop` with object references resolved from `GlobalObjectId`, asset paths, and generic data. `hierarchy` and `project` call internal `DragAndDrop.DropOnHierarchyWindow` / `DropOnProjectBrowserWindow` methods with `perform` controlling whether the drop is only evaluated or actually executed. `select` resolves a global object id into Unity `Selection`. `release` explicitly clears drag payload, pressed pointer buttons, pointer capture, and `GUIUtility.hotControl`. `menu` populates a `DropdownMenu` at a target, reports action names/statuses, or executes a named enabled visible action.

## File channel

`Editor/Channel.cs` implements the durable channel in an explicit directory containing `in.jsonl`, `out.jsonl`, and `cursor.json`. `Start()` subscribes polling to `EditorApplication.update`; `PollOnce()` can also be invoked directly. Input is read with shared read access and framed only at complete newline boundaries, so trailing partial bytes wait for later bytes. CRLF is accepted, UTF-8 is strict, and byte offsets are file-byte offsets.

Each non-empty input line must be a JSON object with a non-empty string or integer `id`. `ChannelLog` converts it to a canonical typed key (`s:` or `n:`) and stores it in `cursor.json` together with `version:1` and the next byte offset. A repeated id is ignored as a duplicate, which makes replay after domain reload idempotent. Parse errors still produce an output line; valid requests execute through the same session. Output lines are canonical JSON envelopes `{ "id": ..., "result": ... }` appended to `out.jsonl`; cursor writes go through a temporary file and replace/move into `cursor.json` after each line.

## Recorder and walk contract

`Editor/Recorder.cs` starts with `record.start` by creating the target directory, creating `frames/`, and truncating `walk.jsonl`. While active, the recorded operations are `scroll`, `pick`, `select`, `carry`, `event`, `menu`, `hierarchy`, `project`, and `release`. Before execution the session captures the target rectangle when the request has one; after execution the recorder repaints, uses the private `GUIView.GrabPixels` path into a render texture, flips rows vertically, writes `frames/NNNNNN.png`, appends one canonical walk tick, and stamps the response with `tick`.

A walk tick has protocol `unity-editor-simulator.walk` and fields `tick`, `req`, `answer`, `frame`, and `geometry`; this is exactly what `contracts/walk.schema.json` describes. Geometry records window/view rectangles, tab offset, pixels-per-point, optional pre-action target rectangle, and optional external Hierarchy/Project window rectangles. `contracts/simulator.schema.json` is the closed request/response/channel schema. `snapshot` uses the same frame/geometry machinery on demand and can include the full element-fact inventory without recording a tick.

## walk-to-stylus adapter

The `walk-to-stylus` zero-dependency Node ESM adapter (`walk.jsonl` -> `stylus` `PointerEvent` JSONL) has moved to the `stylus` repository at `adapters/walk-to-stylus/`.

## Verification surface

`dotnet-tests~/Core.Tests` compiles only `Editor/Core/*.cs` as a .NET console executable and tests canonical JSON, all protocol/event forms, refusal and session laws, channel framing/cursor/idempotency behavior, and schema cleanliness. `dotnet-tests~/UnityCompileCheck` compiles the Unity-facing editor sources as `netstandard2.1` against explicitly supplied Unity managed DLLs. `Tests/Editor/SimulatorTests.cs` contains Unity editor tests for clicks, covering/disabled/hidden/clipped refusal, focus, addressing, drag/session behavior, menus, recording, and channel behavior.
