# team field reference

Repeated scalar keys use the **first** value. Numbered fields appear in template order. Block lists show their first index below.

Key | Aliases | Type | Games | Limits | Default | Enum | Conditions | Repetition | Description
---|---|---|---|---|---|---|---|---|---
name | — | string | ja | — | — | — | Required True | — | Team theme name referenced by .siege UseTeam; should match the filename. Required; the game stops loading with an error without it.
FriendlyShader | — | shaderRef | ja | — | — | — | — | — | Shader displayed above teammates' heads under CGAME.
Classes | — | classList | ja | — | — | — | — | class1 onward | Class slots 1-16 for this team (MAX_SIEGE_CLASSES_PER_TEAM=16); each value names a loaded .scl class. The parser stops at the first missing slot.
Classes.class1 | — | fileRef | ja | — | — | — | — | — | Default class; keep it unlimited so players can join when the team is full
Classes.class2 | — | fileRef | ja | — | — | — | — | — | —
Classes.class3 | — | fileRef | ja | — | — | — | — | — | —
Classes.class4 | — | fileRef | ja | — | — | — | — | — | —
Classes.class5 | — | fileRef | ja | — | — | — | — | — | —
Classes.class6 | — | fileRef | ja | — | — | — | — | — | —
Classes.class7 | — | fileRef | ja | — | — | — | — | — | —
Classes.class8 | — | fileRef | ja | — | — | — | — | — | —
Classes.class9 | — | fileRef | ja | — | — | — | — | — | —
Classes.class10 | — | fileRef | ja | — | — | — | — | — | —
Classes.class11 | — | fileRef | ja | — | — | — | — | — | —
Classes.class12 | — | fileRef | ja | — | — | — | — | — | —
Classes.class13 | — | fileRef | ja | — | — | — | — | — | —
Classes.class14 | — | fileRef | ja | — | — | — | — | — | —
Classes.class15 | — | fileRef | ja | — | — | — | — | — | —
Classes.class16 | — | fileRef | ja | — | — | — | — | — | —
