# holster field reference

Repeated scalar keys use the **last** value. Numbered fields appear in template order. Block lists show their first index below.

Key | Aliases | Type | Games | Limits | Default | Enum | Conditions | Repetition | Description
---|---|---|---|---|---|---|---|---|---
holsterType | — | string | mb2 | — | — | [holster_types](../../Templates/enums/holster_types.json) | — | — | —
boneIndex | — | string | mb2 | — | — | — | — | — | —
posOffset | — | string | mb2 | Regex \s*[+-]?(?:[0-9]+(?:\.[0-9]*)?&#124;\.[0-9]+)\s*,\s*[+-]?(?:[0-9]+(?:\.[0-9]*)?&#124;\.[0-9]+)\s*,\s*[+-]?(?:[0-9]+(?:\.[0-9]*)?&#124;\.[0-9]+)\s* | — | — | — | — | 3 comma-separated components
angOffset | — | string | mb2 | Regex \s*[+-]?(?:[0-9]+(?:\.[0-9]*)?&#124;\.[0-9]+)\s*,\s*[+-]?(?:[0-9]+(?:\.[0-9]*)?&#124;\.[0-9]+)\s*,\s*[+-]?(?:[0-9]+(?:\.[0-9]*)?&#124;\.[0-9]+)\s* | — | — | — | — | 3 comma-separated components
quatOffset | — | string | mb2 | Regex \s*[+-]?(?:[0-9]+(?:\.[0-9]*)?&#124;\.[0-9]+)\s*,\s*[+-]?(?:[0-9]+(?:\.[0-9]*)?&#124;\.[0-9]+)\s*,\s*[+-]?(?:[0-9]+(?:\.[0-9]*)?&#124;\.[0-9]+)\s*,\s*[+-]?(?:[0-9]+(?:\.[0-9]*)?&#124;\.[0-9]+)\s* | — | — | — | — | 4 comma-separated components
