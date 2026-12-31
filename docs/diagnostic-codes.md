# Diagnostic codes

Every problem JediEdit reports carries a stable code such as `JE1003`. The code is shown in the **Diagnostics** pane, in the form validation summary, in the save preflight message and in MCP `validate_assets` and `save_pk3` results, always in parentheses after the location and always with the usual message text. The same problem found through the form, a scan or a save check carries the same code.

Codes are grouped by kind: JE1xxx syntax, JE2xxx structure, JE3xxx value, JE4xxx reference and JE5xxx load error. Severity (error, warning or information) and the major load-error flag are separate from the code, so one code can appear at more than one severity when a format reads the same problem differently. Codes are never reused: when a problem disappears its code is retired, and new problems take the next free number in their group. To add a code, add the constant and catalog entry in `Services/DiagnosticCodes.cs`, add its row here and raise `LastIssued` in `DiagnosticCodeTests`. To retire one, remove its constant, catalog entry and row, and add the number to `DiagnosticCodes.Retired`. The tests check that the lists match and that no issued number is lost or reused.

## Syntax

| Code | Problem |
| --- | --- |
| JE1001 | Text the parser does not recognize; it is preserved or skipped. |
| JE1002 | A value ends at its second quote, so the game ignores the text after it. |
| JE1003 | Several keys share one line, so the game or the form may ignore the rest. |
| JE1004 | The closing brace touches a value and is read as part of that value. |
| JE1005 | The closing brace is on the same line as a value and is skipped. |
| JE1006 | A comment touches the value without a space before the slashes. |
| JE1007 | An unquoted value ends at the first space and the rest of the line is ignored. |
| JE1008 | Comment slashes inside quotes are treated as a comment and cut the value off. |
| JE1009 | A comment between a block name and its opening brace makes the game ignore the block. |
| JE1010 | A block name is not on the same line as its keyword, so the form cannot show it. |
| JE1011 | A list value starts on the key line, so the game reads the line as one name. |

## Structure

| Code | Problem |
| --- | --- |
| JE2001 | A key that is not part of the template for this file. |
| JE2002 | An unrecognized directive that is preserved for editing in Raw. |
| JE2003 | A block the form does not know; it is kept and edited in Raw. |
| JE2004 | A key appears more than once in one block. |
| JE2005 | A block is defined more than once. |
| JE2006 | The same unique-field value is used by more than one entry in a file. |
| JE2007 | A key that must be the first key in its block appears later. |
| JE2008 | A key has no value, so the game reads the next text as its value. |
| JE2009 | Numbered blocks after the first missing number are skipped by the game. |
| JE2010 | More blocks are present than the game keeps. |
| JE2011 | A list appears where the block or field takes no list. |
| JE2012 | A list has no items. |
| JE2013 | A new item has no classname, so maps cannot use it. |
| JE2014 | A granted ability has no class special binding and cannot be used. |

## Value

| Code | Problem |
| --- | --- |
| JE3001 | The value contains a double quote. |
| JE3002 | The value is longer than the blocking length limit for its field. |
| JE3003 | The value is longer than the usual length for its field. |
| JE3004 | The value does not match the pattern required for its field. |
| JE3005 | The value does not start with the prefix its field usually has. |
| JE3006 | The value is not a valid integer. |
| JE3007 | The value is not a valid integer bitmask. |
| JE3008 | The value is not a valid finite number. |
| JE3009 | The value is not a valid boolean. |
| JE3010 | The value is below the minimum for its field. |
| JE3011 | The value is above the maximum for its field. |
| JE3012 | The value is below the usual minimum; the game accepts it. |
| JE3013 | The value is above the usual maximum; the game accepts it. |
| JE3014 | A range value has the wrong number of numbers and is ignored. |
| JE3015 | The game reads only the first numbers of a range value. |
| JE3016 | A vector value is not made of three numbers. |
| JE3017 | An enum index value is not an integer. |
| JE3018 | An enum index is outside the values of its enum. |
| JE3019 | The value is not an allowed value of its enum. |
| JE3020 | A text value is not a known enum value for its field. |
| JE3021 | The game reads only the first flags of a line. |
| JE3022 | A flag level is below the minimum level for its field. |
| JE3023 | A flag level is above the maximum level for its value. |
| JE3024 | A value that must appear alone is combined with others or has a level. |
| JE3025 | A number has no known name here; the game may still accept it. |
| JE3026 | The game ignores the trailing letter of a floating point value. |
| JE3027 | A decimal blade color is outside the hue range from 0 to 1. |
| JE3028 | A number list does not have the expected count of numbers. |
| JE3029 | A number in a number list is missing. |
| JE3030 | A number in a number list is not a number of the expected kind. |
| JE3031 | A force info value is not in rank-side-powers format. |
| JE3032 | Force powers cost more points than the rank allows. |
| JE3033 | Powers from the opposite side are ignored for this side. |
| JE3034 | A fighter mouseYaw magnitude also scales roll from wing damage. |
| JE3035 | A muzzle weapon matches neither pilot weapon. |
| JE3036 | Only two pilot weapons are supported, so this slot is ignored. |
| JE3037 | More than two pilot weapon names are present, but only two can fire. |

## Reference

| Code | Problem |
| --- | --- |
| JE4001 | A referenced team, class, shader, model, sound, effect or image is not in the profile. |
| JE4002 | An effect starts itself again and may never end. |
| JE4003 | A shader image is missing or cannot be resolved. |
| JE4004 | An animation directive has no image frames. |
| JE4005 | This definition is shadowed by a winning copy in another file. |
| JE4006 | A renderer uses the definition from another file, or an empty file falls back to it. |
| JE4007 | Rend2 has no definition for this material; a replacement file omits it. |
| JE4008 | Rend2 ignores a material file that is not next to a shader file. |
| JE4009 | Only one renderer defines this material. |
| JE4010 | A replacement file omits definitions from the file it replaces. |
| JE4011 | A weapon name without the usual prefix only works if a loaded weapon has exactly this class. |
| JE4012 | No loaded item file gives this weapon class a pickup item. |
| JE4013 | No vehicle model is specified, or its tags cannot be checked. |
| JE4014 | The sampled vehicle pose is unavailable, so the bind pose is checked instead. |
| JE4015 | A vehicle field needs a model tag that the loaded model does not have. |
| JE4016 | A turret gunner view tag is not in the loaded model. |
| JE4017 | A vehicle muzzle index is outside the supported range. |
| JE4018 | A muzzle tag has a degenerate triangle and no usable direction. |
| JE4019 | A muzzle points too far off forward in the sampled pose. |
| JE4020 | Muzzles for the same weapon diverge too far in the sampled pose. |
| JE4021 | A numbered model tag is missing, so the game stops before later tags. |
| JE4022 | A wing damage tag name differs from the name fighter effects look for. |
| JE4023 | Left and right wing hit surfaces lie on the same side of the model centerline. |
| JE4024 | No mesh names match fighter hit regions for regional health. |
| JE4025 | Only one side has recognized fighter wing hit surfaces. |
| JE4026 | No incoming references found in the scanned assets or game modules. |

## Load error

| Code | Problem |
| --- | --- |
| JE5001 | The file is UTF-16, which the game probably cannot read. |
| JE5002 | A file, block or value reaches or passes its size limit. |
| JE5003 | A file or block is approaching its size limit. |
| JE5004 | A required field is blank or missing, or its line is absent. |
| JE5005 | A class slot in a team is blank. |
| JE5006 | The last key in a block has no value. |
| JE5007 | A block has no closing brace. |
| JE5008 | A quoted value has no closing quote and runs to the end of the file. |
| JE5009 | A saber blade count is outside the supported range. |
| JE5010 | A weapon attack block has no name. |
| JE5011 | A weapon attack name is not one of the known attacks. |
| JE5012 | A weapon attack name is not followed by an opening brace. |
| JE5013 | A weapon attack keyword is not followed by a name and an opening brace. |
| JE5014 | A text member was not loaded because it is too large or cannot be read. |
