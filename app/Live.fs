module Fuaran.Live.Live

// ============================================================================
//  Serverless live-drive (Phase 295) – Stage 1: same-origin present → audience.
//
//  A *presenting* window drives an *audience* window's UI live, with NO server:
//  the presenter's current tree + each subsequent TreeOp are pushed over a
//  `BroadcastChannel` (same-origin, zero new network egress), and the audience
//  re-renders each update through the shared apply engine – surgically for ops,
//  wholesale for a full tree. It doubles as a credible proof of the live-channel
//  / server-driven story: the architecture already anticipated live updates; this
//  implements the transport as a channel rather than a backend.
//
//  The transport is the `ILiveDriveChannel` seam (Ports.fs); Stage 2 (WebRTC P2P
//  across devices) is a drop-in second implementation of the same seam.
//
//  TRUST: a `LiveDriveMessage` is only ever canonical wire JSON (a tree or a
//  TreeOp) – the same UI-as-data a permalink already puts in the URL. The BYOK
//  key cannot reach this seam: the DU has no case for it, and the codec below
//  round-trips only the wire payload.
// ============================================================================

open Fable.Core
open Fable.Core.JsInterop
open Fuaran.Live.Ports

[<Literal>]
let channelName = "fuaran-live-drive"

// ─── message codec (pure – headlessly testable) ──────────────────────────────

/// Wrap a kind + a raw JSON payload into the channel envelope `{kind,payload}`
/// (payload re-parsed so it rides as JSON, not a string). Emit so it is one
/// JSON round-trip, not hand-rolled string concatenation.
[<Emit("JSON.stringify({ kind: $0, payload: JSON.parse($1) })")>]
let private wrap (kind: string) (payloadJson: string) : string = jsNative

/// Parse an envelope back to `{ kind, payload }` (payload re-serialised to its
/// JSON string), or `null` for anything malformed.
[<Emit("""(function(raw){
  try { var m = JSON.parse(raw);
        if (!m || typeof m.kind !== 'string') return null;
        return { kind: m.kind, payload: JSON.stringify(m.payload) }; }
  catch (e) { return null; }
})($0)""")>]
let private unwrap (raw: string) : obj = jsNative

/// Serialise a live-drive message to a channel string.
let encodeMessage (msg: LiveDriveMessage) : string =
  match msg with
  | LiveDriveMessage.FullTree j -> wrap "tree" j
  | LiveDriveMessage.Op j -> wrap "op" j

/// Parse a channel string back to a message, or `None` if it is not a valid
/// live-drive envelope.
let decodeMessage (raw: string) : LiveDriveMessage option =
  let m = unwrap raw

  if isNull (box m) then
    None
  else
    let kind: string = m?kind
    let payload: string = m?payload

    match kind with
    | "tree" -> Some(LiveDriveMessage.FullTree payload)
    | "op" -> Some(LiveDriveMessage.Op payload)
    | _ -> None

// ─── present → audience delta ─────────────────────────────────────────────────

/// What the presenter should push given the session advanced from `previous` to
/// `next`: the newly-appended TreeOps (surgical) when the op-stream grew, else a
/// full-tree snapshot when the tree was (re)placed, else nothing. Pure – the
/// single place the present-side change detection lives, so it is unit-testable.
let liveDriveDelta (previous: Session.SessionState) (next: Session.SessionState) : LiveDriveMessage list =
  let prevN = List.length previous.Ops
  let nextN = List.length next.Ops

  if nextN > prevN then
    next.Ops |> List.skip prevN |> List.map LiveDriveMessage.Op
  else
    match next.Tree with
    | Some _ when Session.treeJson next <> Session.treeJson previous ->
      [ LiveDriveMessage.FullTree(Session.treeJson next) ]
    | _ -> []

// ─── BroadcastChannel transport (Stage 1) ─────────────────────────────────────

[<Emit("new BroadcastChannel($0)")>]
let private newBroadcastChannel (name: string) : obj = jsNative

/// A same-origin `BroadcastChannel` live-drive channel. `onMessage` fires for
/// each decoded message the audience receives (pass `ignore` on the presenting
/// side, which only sends).
let createBroadcastChannel (onMessage: LiveDriveMessage -> unit) : ILiveDriveChannel =
  let bc = newBroadcastChannel channelName

  bc?onmessage <-
    (fun (ev: obj) ->
      let raw: string = ev?data

      match decodeMessage raw with
      | Some m -> onMessage m
      | None -> ())

  { new ILiveDriveChannel with
      member _.Send(msg: LiveDriveMessage) : unit = bc?postMessage (encodeMessage msg)
      member _.Close() : unit = bc?close () }

// ─── audience-mode detection + window opening ─────────────────────────────────

// The raw probe is Emit-inlined (not exported); `isAudience` wraps it for a real
// callable function. An audience window boots with `?live=audience` in its query.
[<Emit("(typeof window !== 'undefined' && /(?:[?&])live=audience(?:&|$)/.test(window.location.search))")>]
let private audienceProbe () : bool = jsNative

/// Did this window boot as a live-drive audience (`?live=audience`)?
let isAudience () : bool = audienceProbe ()

/// Open an audience window at this page with `?live=audience` (a second tab the
/// presenter drives). No-op-safe headless.
[<Emit("{ if (typeof window !== 'undefined') window.open(window.location.pathname + '?live=audience', '_blank'); }")>]
let openAudienceWindow () : unit = jsNative

// ─── the live-drive child component (Phase 2078) ─────────────────────────────
//
// A `Fuaran.MVU` component over the same-machine transport. Its channel is a
// RESOURCE: the presenter's while the model says it is presenting, the
// audience's for as long as this window is an audience. Nothing outside this
// module holds the channel; the page reaches it by asking this component to
// send.

open Fuaran.MVU
open Fuaran.UI
open Fuaran.UI.Types

type Model =
  {
    /// This window booted as a live audience (`?live=audience`): it subscribes,
    /// renders the received tree, and hides the authoring chrome.
    IsAudience: bool
    /// This authoring window is broadcasting to an audience window.
    Presenting: bool
  }

let init (isAudience: bool) : Model =
  { IsAudience = isAudience
    Presenting = false }

[<RequireQualifiedAccess>]
type Msg =
  /// The present button.
  | TogglePresent
  /// The channel delivered a message (the audience side).
  | Received of LiveDriveMessage
  /// Send these over the channel, when it is open.
  | Send of LiveDriveMessage list
  /// The audience window has had its moment to subscribe: time to sync it.
  | SyncDue

[<RequireQualifiedAccess>]
type Effect =
  /// Send over the open channel.
  | Send of LiveDriveMessage list
  /// Open the audience window.
  | OpenAudience
  /// Wait for the audience window to subscribe, then `SyncDue`.
  | AwaitAudience
  /// A received message for the page to apply (an up-call).
  | Received of LiveDriveMessage
  /// The page sends its current tree as the audience's first sync (an up-call).
  | Sync

[<RequireQualifiedAccess>]
type Resource =
  /// The presenter's channel: sends only.
  | Presenter
  /// The audience's channel: receives only.
  | Audience

let update (msg: Msg) (model: Model) : Model * Step<Msg, Effect> list =
  match msg with
  | Msg.TogglePresent when model.IsAudience -> model, []
  | Msg.TogglePresent when model.Presenting -> { model with Presenting = false }, []
  | Msg.TogglePresent -> { model with Presenting = true }, [ Do Effect.OpenAudience; Do Effect.AwaitAudience ]
  | Msg.Received m -> model, [ Do(Effect.Received m) ]
  | Msg.Send [] -> model, []
  | Msg.Send msgs -> model, [ Do(Effect.Send msgs) ]
  | Msg.SyncDue when model.Presenting -> model, [ Do Effect.Sync ]
  | Msg.SyncDue -> model, []

/// The open presenter channel: set by the resource as it starts, cleared as it
/// stops, and read only by `handle`.
let private channel: ILiveDriveChannel option ref = ref None

let private invocation (kind: string) : Invocation =
  { Kind = "live/" + kind
    Args = None
    Destination = Local }

let handle (effect: Effect) : Handled<Msg> =
  match effect with
  | Effect.Send msgs ->
    { Invocation = invocation "send"
      Perform =
        fun _ ->
          Signal(fun () ->
            match channel.Value with
            | Some ch -> msgs |> List.iter ch.Send
            | None -> ()) }
  | Effect.OpenAudience ->
    { Invocation = invocation "open-audience"
      Perform = fun _ -> Signal openAudienceWindow }
  | Effect.AwaitAudience ->
    { Invocation = invocation "await-audience"
      Perform = fun _ -> Reply(fun deliver -> JS.setTimeout (fun () -> deliver "sync" Msg.SyncDue) 600 |> ignore) }
  // Up-calls the page binds; unbound, they do nothing.
  | Effect.Received _ ->
    { Invocation = invocation "received"
      Perform = fun _ -> Signal ignore }
  | Effect.Sync ->
    { Invocation = invocation "sync"
      Perform = fun _ -> Signal ignore }

let resources (model: Model) : Map<ResourceKey, Resource> =
  if model.IsAudience then
    Map.ofList [ ResourceKey.constant "audience", Resource.Audience ]
  elif model.Presenting then
    Map.ofList [ ResourceKey.constant "presenter", Resource.Presenter ]
  else
    Map.empty

let startResource (resource: Resource) : Started<Msg> =
  match resource with
  | Resource.Presenter ->
    { Invocation = invocation "presenter"
      Start =
        fun _ ->
          let ch = createBroadcastChannel ignore
          channel.Value <- Some ch

          { new System.IDisposable with
              member _.Dispose() =
                ch.Close()
                channel.Value <- None } }
  | Resource.Audience ->
    { Invocation = invocation "audience"
      Start =
        fun emit ->
          let ch = createBroadcastChannel (fun m -> emit "received" (Msg.Received m))

          { new System.IDisposable with
              member _.Dispose() = ch.Close() } }

/// The present control and what it says it does. `hasTree`: there is a tree to
/// present.
let presentPanel (hasTree: bool) (model: Model) : Node<Msg> =
  Fuaran.box
    "fl-livedrive"
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 6)
        Children =
          [ Fuaran.secondaryButton
              "fl-present"
              { Defaults.button<Msg> with
                  Label =
                    TextSource.Literal(
                      if model.Presenting then
                        "◼ Stop presenting"
                      else
                        "▶ Present live to another window"
                    )
                  Disabled = Some(Binding.Static(Some(not hasTree)))
                  OnClick = Action.dispatch Msg.TogglePresent }
            |> (if model.Presenting then
                  Node.withTone ToneVariant.Critical
                else
                  id)
            Fuaran.text
              "fl-livedrive-note"
              (if model.Presenting then
                 "Live – a second window is mirroring this UI. Every prompt/edit streams to it as data; no server, and your key stays here in this tab."
               else
                 "Opens a second window and drives its UI live from here – the UI travels as data over a same-origin channel, not pixels. Your API key never crosses it. To drive another DEVICE, use “Live-drive across devices” near the top.")
            |> Node.withEmphasis Emphasis.Quiet ] }
