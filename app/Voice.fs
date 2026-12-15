module Fuaran.Live.Voice

// ============================================================================
//  Client-only voice input (Phase 401) – "speak a UI into existence".
//
//  The browser's Web Speech API transcribes speech into the existing prompt box,
//  which drives the already-shipped prompt → LLM-emit → render loop UNCHANGED –
//  voice is purely an input adapter over the prompt textarea. No new server, no
//  account, no key beyond the user's own LLM key: the demo itself sends audio
//  nowhere; recognition is the browser's own. A capability check + a graceful
//  fallback keep the playground working where the API is absent, so it stays
//  statically hostable like the rest of fuaran-live.
//
//  The Web Speech surface is browser-only, so it lives behind a thin Emit seam;
//  the one piece of real logic (composing the live prompt from its three parts)
//  is a pure function, unit-testable headlessly.
// ============================================================================

open Fable.Core

// The raw capability probe. `[<Emit>]` functions are inlined at the call site
// and NOT exported, so it is wrapped by `isSupported` below to give a real,
// callable/exportable function (headlessly testable).
[<Emit("(typeof window !== 'undefined' && (('SpeechRecognition' in window) || ('webkitSpeechRecognition' in window)))")>]
let private hasSpeechApi () : bool = jsNative

/// Is a SpeechRecognition implementation available in this browser? Guards
/// against a missing `window` (headless / SSR) so it is safe to call anywhere –
/// a `false` here hides the mic and the rest of the app is unaffected.
let isSupported () : bool = hasSpeechApi ()

/// The live prompt during dictation: the text present when dictation began, then
/// the recognised final segments, then the in-progress interim guess. Pure – the
/// single place the three pieces compose, so the input adapter is unit-testable
/// even though the Web Speech API itself is browser-only.
let composePrompt (baseText: string) (finalText: string) (interimText: string) : string =
  let sep =
    if
      baseText <> ""
      && not (baseText.EndsWith " ")
      && (finalText <> "" || interimText <> "")
    then
      " "
    else
      ""

  baseText + sep + finalText + interimText

/// Start dictation. `onTranscript(finalText, interimText)` fires as results
/// stream – final segments accumulate, interim is the live guess; `onError`
/// carries a Web Speech error code; `onEnd` fires when recognition stops (user
/// stop, endpoint silence, or error). Returns the recognition handle for `stop`.
/// Delegates (not curried F# funcs) so the hand-written JS calls them uncurried.
[<Emit("""(function(onTranscript, onError, onEnd){
  var Ctor = window.SpeechRecognition || window.webkitSpeechRecognition;
  var rec = new Ctor();
  rec.continuous = true;
  rec.interimResults = true;
  rec.lang = (typeof navigator !== 'undefined' && navigator.language) || 'en-US';
  rec.onresult = function(ev){
    var fin = '', interim = '';
    for (var i = 0; i < ev.results.length; i++) {
      var seg = ev.results[i][0] ? ev.results[i][0].transcript : '';
      if (ev.results[i].isFinal) fin += seg; else interim += seg;
    }
    onTranscript.Invoke ? onTranscript.Invoke(fin, interim) : onTranscript(fin, interim);
  };
  rec.onerror = function(ev){
    var code = (ev && ev.error) ? String(ev.error) : 'speech-error';
    (onError.Invoke ? onError.Invoke(code) : onError(code));
  };
  rec.onend = function(){ (onEnd.Invoke ? onEnd.Invoke() : onEnd()); };
  try { rec.start(); } catch (e) { (onError.Invoke ? onError.Invoke('start-failed') : onError('start-failed')); }
  return rec;
})($0, $1, $2)""")>]
let start (onTranscript: System.Action<string, string>) (onError: System.Action<string>) (onEnd: System.Action) : obj =
  jsNative

/// Stop a recognition handle. Harmless if it is already stopped or null.
[<Emit("{ try { if ($0) $0.stop(); } catch (e) {} }")>]
let stop (handle: obj) : unit = jsNative

/// A friendly, user-facing message for a Web Speech error code.
let friendlyError (code: string) : string =
  match code with
  | "not-allowed"
  | "service-not-allowed" -> "Microphone permission was denied. Allow mic access in your browser to dictate."
  | "no-speech" -> "No speech was detected – tap Speak and try again."
  | "audio-capture" -> "No microphone was found."
  | "network" -> "Your browser's speech service is unreachable right now."
  | "aborted" -> "Dictation stopped."
  | other -> "Speech recognition error: " + other

// ─── the voice child component (Phase 2078) ──────────────────────────────────
//
// A `Fuaran.MVU` component. The live recognition is a RESOURCE held while the
// model says it is listening: the host starts it when `Listening` turns true and
// stops it when it turns false, so no handle lives anywhere else and nothing
// stops it by hand. What is heard is composed with the prompt the visitor had
// typed when dictation began, and handed to the page (an up-call), which owns
// the prompt.

open Fuaran.MVU
open Fuaran.UI
open Fuaran.UI.Types

type Model =
  {
    /// The browser offers speech recognition; without it the mic is absent.
    Supported: bool
    /// Dictation is in flight.
    Listening: bool
    /// The prompt text captured as dictation began, which speech is appended to.
    Base: string
  }

let init (supported: bool) : Model =
  { Supported = supported
    Listening = false
    Base = "" }

[<RequireQualifiedAccess>]
type Msg =
  /// The mic button, carrying the prompt as typed now.
  | Toggle of prompt: string
  /// Recognition heard this much: the committed text and the text still forming.
  | Heard of finalText: string * interimText: string
  /// Recognition reported an error code.
  | Failed of code: string
  /// Recognition ended on its own.
  | Ended

[<RequireQualifiedAccess>]
type Effect =
  /// The prompt, recomposed from what was heard (an up-call: the prompt is the page's).
  | Prompt of string
  /// The page's error line: a failure to show, or None to clear it (an up-call).
  | Error of string option

[<RequireQualifiedAccess>]
type Resource = | Recognition

let update (msg: Msg) (model: Model) : Model * Step<Msg, Effect> list =
  match msg with
  | Msg.Toggle _ when not model.Supported -> model, []
  | Msg.Toggle _ when model.Listening -> { model with Listening = false }, []
  | Msg.Toggle prompt ->
    { model with
        Listening = true
        Base = prompt },
    [ Do(Effect.Error None) ]
  | Msg.Heard(finalText, interimText) -> model, [ Do(Effect.Prompt(composePrompt model.Base finalText interimText)) ]
  | Msg.Failed code ->
    // "aborted" (the visitor's own stop) and "no-speech" end quietly; only a
    // genuine failure (permission, no mic, service unreachable) is shown.
    { model with Listening = false },
    (if code = "aborted" || code = "no-speech" then
       []
     else
       [ Do(Effect.Error(Some(friendlyError code))) ])
  | Msg.Ended -> { model with Listening = false }, []

/// Both effects are up-calls the page binds; a host that lifted this component
/// without binding them performs nothing.
let handle (effect: Effect) : Handled<Msg> =
  { Invocation =
      { Kind =
          (match effect with
           | Effect.Prompt _ -> "voice/prompt"
           | Effect.Error _ -> "voice/error")
        Args = None
        Destination = Local }
    Perform = fun _ -> Signal ignore }

/// The recognition runs while the model is listening.
let resources (model: Model) : Map<ResourceKey, Resource> =
  if model.Listening then
    Map.ofList [ ResourceKey.constant "recognition", Resource.Recognition ]
  else
    Map.empty

/// Start the browser's recognition; disposing it stops it. Audio goes nowhere
/// this page sends it: recognition is the browser's own.
let startResource (_: Resource) : Started<Msg> =
  { Invocation =
      { Kind = "voice/recognition"
        Args = None
        Destination = Local }
    Start =
      fun emit ->
        let handle =
          start
            (System.Action<string, string>(fun finalText interimText ->
              emit "heard" (Msg.Heard(finalText, interimText))))
            (System.Action<string>(fun code -> emit "failed" (Msg.Failed code)))
            (System.Action(fun () -> emit "ended" Msg.Ended))

        { new System.IDisposable with
            member _.Dispose() = stop handle } }

/// The mic button, beside Send (absent where the browser has no recognition).
/// `prompt` is the prompt as typed now; `busy` is a run in flight.
let micButton (prompt: string) (busy: bool) (model: Model) : Node<Msg> option =
  if not model.Supported then
    None
  else
    Fuaran.secondaryButton
      "fl-mic"
      { Defaults.button<Msg> with
          Label =
            TextSource.Literal(
              if model.Listening then
                "● Listening… tap to stop"
              else
                "🎤 Speak"
            )
          Disabled = Some(Binding.Static(Some busy))
          OnClick = Action.dispatch (Msg.Toggle prompt) }
    |> Node.withTooltip (
      TextSource.Literal "Dictate your prompt – the demo sends audio nowhere; your browser does the speech recognition"
    )
    |> (if model.Listening then
          Node.withTone ToneVariant.Critical
        else
          id)
    |> Some

/// The line under the prompt saying what the mic does, or what it is doing.
let note (model: Model) : Node<Msg> option =
  if not model.Supported then
    None
  else
    Fuaran.text
      "fl-voice-note"
      (if model.Listening then
         "Listening… speak your prompt, then tap Send. Your audio never reaches our servers – there are none."
       else
         "Or tap Speak and say it – e.g. \"build me a dashboard with a revenue chart and a filter\". Audio stays in your browser.")
    |> Node.withEmphasis Emphasis.Quiet
    |> Some
