module Fuaran.Live.Permalink

// ============================================================================
//  Shareable-creation permalinks (F# port of src/session/permalink.ts).
//
//  A creation is shared by encoding its canonical wire JSON into the URL
//  fragment (`#t=<base64>`) – client-only, nothing leaves the browser, the link
//  IS the data. Opening such a link restores the same folded tree a fresh
//  emission would (with inert closures by design). Encode/decode go through the
//  same `Fuaran.UI.Ops` / `CanonicalJson` codec and pre-emit validator gate
//  that the rest of the playground trusts.
// ============================================================================

open Fable.Core
open Fuaran.UI.Types
open Fuaran.UI.Ops.Types

module Decode = Fuaran.UI.Ops.JsonDecode
module Canon = Fuaran.UI.OpStream.Abstractions.CanonicalJson

/// Maximum encoded `#t=` payload size in UTF-8 bytes before rejecting.
let maxPayloadBytes = 131072

/// Maximum decoded canonical wire JSON size in UTF-8 bytes before rejecting.
let maxDecodedBytes = 262144

// UTF-8-safe base64 without deprecated escape/unescape.
[<Emit("""(function(s){
  var bytes = new TextEncoder().encode(s);
  var bin = '';
  for (var i = 0; i < bytes.length; i++) bin += String.fromCharCode(bytes[i]);
  return btoa(bin);
})($0)""")>]
let private b64encode (s: string) : string = jsNative

[<Emit("""(function(b){
  var bin = atob(b);
  var bytes = new Uint8Array(bin.length);
  for (var i = 0; i < bin.length; i++) bytes[i] = bin.charCodeAt(i);
  return new TextDecoder('utf-8', { fatal: true }).decode(bytes);
})($0)""")>]
let private b64decode (s: string) : string = jsNative

[<Emit("new TextEncoder().encode($0).length")>]
let private utf8ByteLength (s: string) : int = jsNative

[<Emit("encodeURIComponent($0)")>]
let private uriEncode (s: string) : string = jsNative

[<Emit("decodeURIComponent($0)")>]
let private uriDecode (s: string) : string = jsNative

[<Emit("(window.location.origin + window.location.pathname)")>]
let private pageBase (unit: unit) : string = jsNative

[<Emit("(window.location.hash || '')")>]
let private currentHash (unit: unit) : string = jsNative

[<Emit("{ window.location.hash = $0; }")>]
let private writeHash (h: string) : unit = jsNative

[<Literal>]
let private prefix = "#t="

/// The canonical wire JSON of `tree`, base64-encoded for a URL fragment.
let encode (tree: Node<obj>) : string = b64encode (Canon.encodeNode tree)

/// Decode a fragment payload through the strict wire decoder (the same gate
/// `Session.ingest` and `SiteView.loadPages` use), enforcing the byte cap and
/// returning `Error` with the refusal message on invalid input.
let decode (payload: string) : Result<Node<obj>, string> =
  if payload = "" then
    Error "Empty permalink payload."
  elif utf8ByteLength payload > maxPayloadBytes then
    Error(sprintf "Permalink payload exceeds the %d-byte limit." maxPayloadBytes)
  else
    let decodedJson =
      try
        Ok(b64decode payload)
      with _ ->
        Error "Invalid base64 permalink payload."

    match decodedJson with
    | Error msg -> Error msg
    | Ok json when utf8ByteLength json > maxDecodedBytes ->
      Error(sprintf "Decoded permalink tree exceeds the %d-byte limit." maxDecodedBytes)
    | Ok json ->
      match Decode.decodeNode json with
      | Error e -> Error e.Message
      | Ok node ->
        // `decodeNode` yields a `WireTree` (inert closures by design); reify to the
        // raw `Node<obj>` the permalink round-trip encodes + the preview renders.
        Ok(WireTree.reify node)

/// A full shareable URL for `tree` (this page + the `#t=` fragment).
let shareUrl (tree: Node<obj>) : string =
  pageBase () + prefix + uriEncode (encode tree)

/// Write `tree` into the live URL fragment (so a copy of the address bar shares it).
let writeToHash (tree: Node<obj>) : unit =
  writeHash (prefix + uriEncode (encode tree))

/// The tree carried by the current URL fragment on load, if any (`None` when
/// no `#t=` fragment is present; `Some (Error msg)` when invalid).
let fromHash () : Result<Node<obj>, string> option =
  let h = currentHash ()

  if h.StartsWith(prefix) then
    let raw = h.Substring(prefix.Length)

    try
      Some(decode (uriDecode raw))
    with _ ->
      Some(Error "Malformed URI encoding in permalink fragment.")
  else
    None

/// Flat probe for headless tests: decode a payload and return `{ Ok; Error }`.
let decodeFlat (payload: string) : {| Ok: bool; Error: string |} =
  match decode payload with
  | Ok _ -> {| Ok = true; Error = "" |}
  | Error msg -> {| Ok = false; Error = msg |}

/// Flat probe for headless tests: encode canonical or valid wire JSON into a payload.
let encodeWire (wireJson: string) : string =
  match Decode.decodeNode wireJson with
  | Ok node -> encode (WireTree.reify node)
  | Error _ -> ""

/// Flat probe for headless tests: encode wire JSON into a full shareable URL.
let shareUrlWire (wireJson: string) : string =
  match Decode.decodeNode wireJson with
  | Ok node -> shareUrl (WireTree.reify node)
  | Error _ -> ""

/// Flat probe for headless tests: read `fromHash ()` as `{ Present; Ok; Error }`.
let fromHashFlat
  ()
  : {| Present: bool
       Ok: bool
       Error: string |}
  =
  match fromHash () with
  | None ->
    {| Present = false
       Ok = false
       Error = "" |}
  | Some(Ok _) ->
    {| Present = true
       Ok = true
       Error = "" |}
  | Some(Error msg) ->
    {| Present = true
       Ok = false
       Error = msg |}

/// Diagnostic (for the permalink test): does `wireJson` survive a full
/// decode → encode-to-fragment → decode round-trip byte-identically (canonical
/// JSON)? `false` for a non-decodable or validator-rejected input.
let roundTrips (wireJson: string) : bool =
  match Decode.decodeNode wireJson with
  | Error _ -> false
  | Ok wire ->
    let tree = WireTree.reify wire

    match decode (encode tree) with
    | Ok restored -> Canon.encodeNode restored = Canon.encodeNode tree
    | Error _ -> false
