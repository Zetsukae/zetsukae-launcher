# Achievements for games started by the Zetsukae Launcher.
#
# Add this file as an autoload named ZetsukaeLauncher, then call:
#   ZetsukaeLauncher.unlock("FIRST_STEP")
# From C#:
#   GetNode("/root/ZetsukaeLauncher").Call("unlock", "FIRST_STEP");
#
# Outside the launcher (Steam, the editor, a zip) nothing happens, so it is safe to call next to Steam's own unlock.
# Unlocking the same achievement again does no harm.
extends Node

const VARIABLE := "ZETSUKAE_LAUNCHER_ACHIEVEMENTS"

var _inbox := ""
var _sent := {}


func _ready() -> void:
	_inbox = OS.get_environment(VARIABLE)


# True when the launcher started the game.
func is_active() -> bool:
	return _inbox != ""


# Ids use capital letters, digits and underscores, up to 64 characters.
func unlock(id: String) -> void:
	if _inbox == "" or _sent.has(id) or not _valid(id):
		return
	var file := FileAccess.open(_inbox, FileAccess.READ_WRITE if FileAccess.file_exists(_inbox) else FileAccess.WRITE)
	if file == null:
		return
	file.seek_end()
	file.store_string(id + "\n")
	file.close()
	_sent[id] = true


func _valid(id: String) -> bool:
	if id.length() == 0 or id.length() > 64:
		return false
	for c in id:
		if not ((c >= "A" and c <= "Z") or (c >= "0" and c <= "9") or c == "_"):
			return false
	return true
