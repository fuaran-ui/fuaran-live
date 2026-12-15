module Fuaran.Live.Pair

// ============================================================================
//  Cross-device live-drive pairing (Phase 295 Stage 2), as a child component
//  of the playground (Phase 2078).
//
//  The two devices exchange an offer and an answer out of band (a QR, a link,
//  a pasted code) and then talk over a WebRTC data channel. The peer — the
//  presenter's offerer, or the joiner's answerer — is a RESOURCE: it runs while
//  the model says this device is presenting, or has submitted an offer to
//  answer, and is torn down when the model stops saying so. Nothing outside
//  this module holds a peer or its channel; the page reaches the channel by
//  asking this component to send.
// ============================================================================

open Fable.Core
open Fuaran.MVU
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.Live.Ports

type Role =
  | Presenter
  | Joiner

/// The handshake. `Offer`/`Answer` are the tokens THIS side produced to hand
/// over; `OfferInput`/`AnswerInput` are the paste boxes for the peer's token;
/// `Answering` is the offer token the joiner submitted, which its answerer is
/// built from; `Status` mirrors the live connection.
type Model =
  { Role: Role option
    Offer: string
    OfferInput: string
    Answer: string
    AnswerInput: string
    Answering: string
    Status: WebRtc.PeerState
    Error: string option }

let empty: Model =
  { Role = None
    Offer = ""
    OfferInput = ""
    Answer = ""
    AnswerInput = ""
    Answering = ""
    Status = WebRtc.PeerState.New
    Error = None }

/// The first model. A device that followed a `?live=pair` link lands in the
/// joiner panel; one that followed a full join link (`offer`) starts answering
/// at once.
let init (joinRequested: bool) (offer: string) : Model =
  if joinRequested then
    { empty with
        Role = Some Joiner
        OfferInput = offer
        Answering = offer
        Status =
          (if offer <> "" then
             WebRtc.PeerState.Connecting
           else
             WebRtc.PeerState.New) }
  else
    empty

/// The data channel is open.
let connected (model: Model) : bool =
  model.Status = WebRtc.PeerState.Connected

[<RequireQualifiedAccess>]
type Msg =
  | Start
  | Join
  | OfferReady of string
  | SetOfferInput of string
  | SubmitOffer
  | AnswerReady of string
  | SetAnswerInput of string
  | SubmitAnswer
  | StateChanged of WebRtc.PeerState
  | Failed of string
  | Cancel
  /// The channel delivered a message (the joiner side).
  | Received of LiveDriveMessage
  /// Send these over the channel, when it is open.
  | Send of LiveDriveMessage list

[<RequireQualifiedAccess>]
type Effect =
  /// The presenter applies the joiner's answer.
  | AcceptAnswer of string
  /// Send over the open channel.
  | Send of LiveDriveMessage list
  /// A received message for the page to apply (an up-call).
  | Received of LiveDriveMessage
  /// The presenter's channel opened: the page sends its tree as the joiner's
  /// first sync (an up-call).
  | Sync

[<RequireQualifiedAccess>]
type Resource =
  | Offerer
  | Answerer of offer: string

let update (msg: Msg) (model: Model) : Model * Step<Msg, Effect> list =
  match msg with
  | Msg.Start ->
    { empty with
        Role = Some Presenter
        Status = WebRtc.PeerState.Connecting },
    []
  | Msg.Join -> { empty with Role = Some Joiner }, []
  | Msg.OfferReady token -> { model with Offer = token }, []
  | Msg.SetOfferInput s -> { model with OfferInput = s }, []
  | Msg.SubmitOffer ->
    // The paste box takes a bare pairing code OR a full join link — the
    // presenter's share surface hands out links.
    match WebRtc.offerTokenOf model.OfferInput with
    | "" -> model, []
    | token ->
      { model with
          Answering = token
          Status = WebRtc.PeerState.Connecting
          Error = None },
      []
  | Msg.AnswerReady token -> { model with Answer = token }, []
  | Msg.SetAnswerInput s -> { model with AnswerInput = s }, []
  | Msg.SubmitAnswer ->
    match model.AnswerInput.Trim() with
    | "" -> model, []
    | token -> { model with Error = None }, [ Do(Effect.AcceptAnswer token) ]
  | Msg.StateChanged st ->
    // The presenter syncs the joiner once the data channel opens.
    { model with Status = st },
    (match st, model.Role with
     | WebRtc.PeerState.Connected, Some Presenter -> [ Do Effect.Sync ]
     | _ -> [])
  | Msg.Failed message ->
    { model with
        Error = Some message
        Status = WebRtc.PeerState.Failed },
    []
  | Msg.Cancel -> empty, []
  | Msg.Received m -> model, [ Do(Effect.Received m) ]
  | Msg.Send [] -> model, []
  | Msg.Send msgs -> model, [ Do(Effect.Send msgs) ]

/// The running peer's handles: set by its resource as it starts, cleared as it
/// stops, and read only by `handle`.
let private channel: ILiveDriveChannel option ref = ref None
let private offerer: WebRtc.IWebRtcOfferer option ref = ref None

let private invocation (kind: string) : Invocation =
  { Kind = "pair/" + kind
    Args = None
    Destination = Local }

let handle (effect: Effect) : Handled<Msg> =
  match effect with
  | Effect.AcceptAnswer token ->
    { Invocation = invocation "accept-answer"
      Perform =
        fun _ ->
          Reply(fun deliver ->
            match offerer.Value with
            | Some o when not (o.AcceptAnswer token) -> deliver "failed" (Msg.Failed "That isn't a valid answer code.")
            | _ -> ()) }
  | Effect.Send msgs ->
    { Invocation = invocation "send"
      Perform =
        fun _ ->
          Signal(fun () ->
            match channel.Value with
            | Some ch -> msgs |> List.iter ch.Send
            | None -> ()) }
  // Up-calls the page binds; unbound, they do nothing.
  | Effect.Received _ ->
    { Invocation = invocation "received"
      Perform = fun _ -> Signal ignore }
  | Effect.Sync ->
    { Invocation = invocation "sync"
      Perform = fun _ -> Signal ignore }

let resources (model: Model) : Map<ResourceKey, Resource> =
  match model.Role with
  | Some Presenter -> Map.ofList [ ResourceKey.constant "offerer", Resource.Offerer ]
  | Some Joiner when model.Answering <> "" ->
    Map.ofList [ ResourceKey.named "answerer" model.Answering, Resource.Answerer model.Answering ]
  | _ -> Map.empty

/// Stopping a peer closes its transport and drops every handle.
let private stopping () : System.IDisposable =
  { new System.IDisposable with
      member _.Dispose() =
        channel.Value |> Option.iter (fun ch -> ch.Close())
        channel.Value <- None
        offerer.Value <- None }

let startResource (resource: Resource) : Started<Msg> =
  match resource with
  | Resource.Offerer ->
    { Invocation = invocation "offerer"
      Start =
        fun emit ->
          let o = WebRtc.createOfferer ignore (fun s -> emit "state" (Msg.StateChanged s))
          offerer.Value <- Some o
          channel.Value <- Some o.Channel

          Async.StartImmediate(
            async {
              let! token = o.GenerateOffer()
              emit "offer" (Msg.OfferReady token)
            }
          )

          stopping () }
  | Resource.Answerer offer ->
    { Invocation = invocation "answerer"
      Start =
        fun emit ->
          match
            WebRtc.createAnswerer offer (fun m -> emit "received" (Msg.Received m)) (fun s ->
              emit "state" (Msg.StateChanged s))
          with
          | Some answerer ->
            channel.Value <- Some answerer.Channel

            Async.StartImmediate(
              async {
                let! token = answerer.GenerateAnswer()
                emit "answer" (Msg.AnswerReady token)
              }
            )

            stopping ()
          | None ->
            emit "failed" (Msg.Failed "That isn't a valid pairing code.")
            stopping () }

// ─── the view ────────────────────────────────────────────────────────────────

let pairStatusText (s: WebRtc.PeerState) : string =
  match s with
  | WebRtc.PeerState.New -> ""
  | WebRtc.PeerState.Connecting -> "Connecting…"
  | WebRtc.PeerState.Connected -> "✓ Connected – driving live, peer-to-peer"
  | WebRtc.PeerState.Disconnected -> "Disconnected – the peer may have closed their tab"
  | WebRtc.PeerState.Failed -> "Connection failed – cancel and try again"
  | WebRtc.PeerState.Closed -> "Connection closed"

let private column (nodeId: string) (gap: int) (children: Node<Msg> list) : Node<Msg> =
  Fuaran.box
    nodeId
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some gap)
        Children = children }

let private row (nodeId: string) (children: Node<Msg> list) : Node<Msg> =
  Fuaran.box
    nodeId
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 10)
        Children = children }

let private step (nodeId: string) (text: string) : Node<Msg> =
  Fuaran.text nodeId text |> Node.withEmphasis Emphasis.Loud

/// A token as a QR code, drawn as the page's own vector drawing: one path of
/// the dark runs, on a light quiet zone four modules wide. A QR reads dark on
/// light in either theme, so its two colours are fixed rather than themed.
let private qr (nodeId: string) (token: string) : Node<Msg> option =
  let modules = WebRtc.qrModules token

  if modules.Length = 0 then
    None
  else
    let size = float modules.Length + 8.0
    let point x y : DrawPoint = { X = x; Y = y }

    let runs =
      [ for r in 0 .. modules.Length - 1 do
          let line = modules[r]
          let mutable c = 0

          while c < line.Length do
            if line[c] then
              let start = c

              while c < line.Length && line[c] do
                c <- c + 1

              let x0, x1, y = float start + 4.0, float c + 4.0, float r + 4.0

              yield!
                [ CurveCommand.MoveTo(point x0 y)
                  CurveCommand.LineTo(point x1 y)
                  CurveCommand.LineTo(point x1 (y + 1.0))
                  CurveCommand.LineTo(point x0 (y + 1.0))
                  CurveCommand.Close ]
            else
              c <- c + 1 ]

    let paint (colour: string) =
      { Defaults.drawStyle with
          Fill = Some(Binding.Static(Some colour)) }

    Fuaran.drawingSpec
      nodeId
      { Description = None
        Handles = []
        Manipulation = None
        Shapes =
          [ Shape.Rectangle(0.0, 0.0, size, size, None, paint "#ffffff")
            Shape.Curve(runs, paint "#000000") ]
        Style = Defaults.drawStyle
        Title = Some(TextSource.Literal "Pairing QR code")
        ViewBox =
          { MinX = 0.0
            MinY = 0.0
            Width = size
            Height = size } }
    |> Some

/// A generated handshake token, shown as a scannable QR (when it fits one), the
/// token itself, and its copy button: the thing the operator carries to the
/// other device.
let pairTokenShare (nodeId: string) (stepText: string) (token: string) : Node<Msg> =
  column
    nodeId
    6
    [ step (nodeId + "-step") stepText
      if token = "" then
        Fuaran.text (nodeId + "-wait") "Generating pairing code…"
        |> Node.withEmphasis Emphasis.Quiet
      else
        row
          (nodeId + "-share")
          [ match qr (nodeId + "-qr") token with
            | Some code -> code
            | None -> ()
            column
              (nodeId + "-text")
              6
              [ Fuaran.text (nodeId + "-code") token
                Fuaran.secondaryButton
                  (nodeId + "-copy")
                  { Defaults.button<Msg> with
                      Label = TextSource.Literal "Copy code"
                      OnClick = Action.WriteToClipboard(TextSource.Literal token) } ] ] ]

/// A paste box for the peer's token, and the button that consumes it.
let pairTokenPaste
  (nodeId: string)
  (stepText: string)
  (value: string)
  (label: string)
  (submit: string)
  (onInput: string -> Msg)
  (onSubmit: Msg)
  : Node<Msg> =
  column
    nodeId
    6
    [ step (nodeId + "-step") stepText
      Fuaran.form
        (nodeId + "-form")
        { Defaults.form with
            SubmitLabel = TextSource.Literal submit
            // A blank paste is refused at submission by the renderer's required
            // gate, and by `update` besides; disabling the form would disable
            // the paste box with it.
            OnSubmit = Action.dispatch onSubmit
            Fields =
              [ { Id = nodeId + "-code"
                  Label = TextSource.Literal label
                  Kind = FormFieldKind.textAreaControl (Binding.Static(Some value), 3, onInput >> Action.dispatch)
                  Required = true
                  Help = None
                  Rule = None
                  Affordance = None } ] } ]

let pairPanel (model: Model) : Node<Msg> =
  let status =
    match pairStatusText model.Status with
    | "" -> None
    | text ->
      Fuaran.text "fl-pair-status" text
      |> (match model.Status with
          | WebRtc.PeerState.Connected -> Node.withTone ToneVariant.Success >> Node.withEmphasis Emphasis.Loud
          | WebRtc.PeerState.Failed -> Node.withTone ToneVariant.Critical >> Node.withEmphasis Emphasis.Loud
          | _ -> id)
      |> Some

  let error =
    model.Error
    |> Option.map (fun e -> Fuaran.text "fl-pair-error" e |> Node.withTone ToneVariant.Critical)

  let cancel =
    Fuaran.secondaryButton
      "fl-pair-cancel"
      { Defaults.button<Msg> with
          Label = TextSource.Literal(if connected model then "◼ End session" else "Cancel")
          OnClick = Action.dispatch Msg.Cancel }

  let panel (title: string) (children: Node<Msg> list) =
    column
      "fl-pair"
      12
      [ Fuaran.heading
          "fl-pair-title"
          { Level = 3
            Text = TextSource.Literal title }
        yield! children
        match status with
        | Some s -> s
        | None -> ()
        match error with
        | Some e -> e
        | None -> ()
        cancel ]
    |> Node.withAppearance Appearance.Outline

  match model.Role with
  | None ->
    column
      "fl-pair-entry"
      6
      [ row
          "fl-pair-entry-head"
          [ Fuaran.text "fl-pair-entry-title" "📱 Live-drive across devices"
            |> Node.withEmphasis Emphasis.Loud
            Fuaran.secondaryButton
              "fl-pair-start"
              { Defaults.button<Msg> with
                  Label = TextSource.Literal "🔗 Pair a device"
                  OnClick = Action.dispatch Msg.Start }
            Fuaran.button
              "fl-pair-join"
              { Defaults.button<Msg> with
                  Label = TextSource.Literal "Join a paired session →"
                  OnClick = Action.dispatch Msg.Join }
            |> Node.withAppearance Appearance.Plain ]
        Fuaran.text
          "fl-pair-note"
          "Drive a second device's UI live over a peer-to-peer WebRTC link – scan a QR to connect, no server, no account. The UI travels as data; a STUN server only helps the two find each other, and your API key never crosses the link."
        |> Node.withRole StyleRole.Caption ]
  | Some Presenter ->
    panel
      "Pair a device – you are presenting"
      [ pairTokenShare
          "fl-pair-offer"
          "1. Scan this QR with the other device's camera – it opens this site and starts joining automatically. \
(Or send that device the link below – pasting it into “Join a paired session” works too.)"
          (if model.Offer = "" then
             ""
           else
             WebRtc.joinLinkFor model.Offer)
        pairTokenPaste
          "fl-pair-answer-paste"
          "2. Paste the answer code the other device shows back, then connect:"
          model.AnswerInput
          "Answer code from the other device"
          "Connect"
          Msg.SetAnswerInput
          Msg.SubmitAnswer ]
  | Some Joiner ->
    panel
      "Join a paired session"
      [ pairTokenPaste
          "fl-pair-offer-paste"
          "1. Paste the join link (or pairing code) from the presenting device:"
          model.OfferInput
          "Join link or pairing code"
          "Generate answer"
          Msg.SetOfferInput
          Msg.SubmitOffer
        if model.Answer <> "" then
          pairTokenShare
            "fl-pair-answer"
            "2. Send this answer code back to the presenting device (copy it into a chat) and paste it there:"
            model.Answer ]
