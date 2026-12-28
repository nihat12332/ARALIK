
import json
import voice
print(voice.tapes(("en",), (3, 6, 8)))
print(voice.announcements(("en",)))
print(json.dumps(voice.calls(("en",))))
