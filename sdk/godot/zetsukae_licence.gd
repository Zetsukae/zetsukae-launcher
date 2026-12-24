class_name ZetsukaeLicence
## Licence check for games sold through the Zetsukae Launcher.
##
## The launcher starts a paid game with its licence: the ticket the server signed. A copy installed by the launcher
## (it has the launcher's build.json beside it) and started without a valid ticket opens the launcher instead, which
## checks the key and starts the game properly. Steam copies, zips and the editor are never stopped.
##
## Call it first thing, in the first autoload:
##   var verdict := ZetsukaeLicence.verdict("my-game", PUBLIC_KEY)
##   if verdict != "":
##       ZetsukaeLicence.reopen("my-game", verdict)
##       get_tree().quit()
##
## PUBLIC_KEY is the server's public key (the "publicKey" the launcher is built with). It is not secret.
## Anyone who changes the game's files can remove this check: it keeps honest players honest.

const TICKET := "ZETSUKAE_LAUNCHER_TICKET"
const PLAY := "--play"
const REFUSED := "--licence-refused"


## "" if the game may start. "play" when it should be started from the launcher, "refused" when its ticket did not hold.
static func verdict(game_id: String, public_key: String) -> String:
	var folder := OS.get_executable_path().get_base_dir()
	if OS.has_feature("editor") or not FileAccess.file_exists(folder.path_join("build.json")):
		return ""
	var ticket := OS.get_environment(TICKET)
	if ticket == "":
		return "play"
	return "" if is_valid(ticket, game_id, public_key, Time.get_unix_time_from_system()) else "refused"


## Opens the launcher on this game. Without the launcher's note of where it is, says so instead.
## A launcher too old to hand over the ticket would start the game again and again: the second time within
## 30 seconds, the game asks for a newer launcher instead.
static func reopen(game_id: String, why: String) -> void:
	var last := "user://zetsukae_launcher_reopened"
	var now := Time.get_unix_time_from_system()
	var before := float(FileAccess.get_file_as_string(last)) if FileAccess.file_exists(last) else 0.0
	if now - before < 30.0:
		DirAccess.remove_absolute(ProjectSettings.globalize_path(last))
		OS.alert("This game needs a newer Zetsukae Launcher. Update the launcher, then start the game from it.", "Zetsukae Launcher")
		return
	var stamp := FileAccess.open(last, FileAccess.WRITE)
	if stamp:
		stamp.store_string(str(now))
		stamp.close()
	var file := OS.get_executable_path().get_base_dir().path_join("launcher.json")
	var note: Variant = JSON.parse_string(FileAccess.get_file_as_string(file)) if FileAccess.file_exists(file) else null
	var command: Array = note.get("command", []) if note is Dictionary else []
	if command.is_empty():
		OS.alert("Start this game from the Zetsukae Launcher.", "Zetsukae Launcher")
		return
	var environment: Dictionary = note.get("environment", {})
	for name: String in environment:
		OS.set_environment(name, str(environment[name]))
	var args: PackedStringArray = []
	for part: Variant in command.slice(1):
		args.append(str(part))
	args.append_array([REFUSED if why == "refused" else PLAY, game_id])
	if OS.create_process(str(command[0]), args) < 0:
		OS.alert("Start this game from the Zetsukae Launcher.", "Zetsukae Launcher")


## The ticket is base64url(body) "." base64url(signature): ECDSA P-256 with SHA-256, r and s of 32 bytes each.
static func is_valid(ticket: String, game_id: String, public_key: String, now: float) -> bool:
	var parts := ticket.split(".")
	if parts.size() != 2:
		return false
	var body := _from_base64url(parts[0])
	var signature := _from_base64url(parts[1])
	if body.is_empty() or signature.size() != 64:
		return false
	var key := CryptoKey.new()
	if key.load_from_string(public_key, true) != OK:
		return false
	var hashing := HashingContext.new()
	hashing.start(HashingContext.HASH_SHA256)
	hashing.update(body)
	if not Crypto.new().verify(HashingContext.HASH_SHA256, hashing.finish(), _der(signature), key):
		return false
	var data: Variant = JSON.parse_string(body.get_string_from_utf8())
	if not data is Dictionary:
		return false
	return str(data.get("game", "")) == game_id and float(data.get("expiresAt", 0)) > now


static func _from_base64url(text: String) -> PackedByteArray:
	var plain := text.replace("-", "+").replace("_", "/")
	while plain.length() % 4 != 0:
		plain += "="
	return Marshalls.base64_to_raw(plain)


# The signature as DER, which is what Godot checks.
static func _der(signature: PackedByteArray) -> PackedByteArray:
	var r := _integer(signature.slice(0, 32))
	var s := _integer(signature.slice(32, 64))
	var out := PackedByteArray([0x30, r.size() + s.size()])
	out.append_array(r)
	out.append_array(s)
	return out


static func _integer(value: PackedByteArray) -> PackedByteArray:
	var start := 0
	while start < value.size() - 1 and value[start] == 0:
		start += 1
	var digits := value.slice(start)
	if digits[0] & 0x80:
		digits.insert(0, 0)
	var out := PackedByteArray([0x02, digits.size()])
	out.append_array(digits)
	return out
