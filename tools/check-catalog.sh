#!/usr/bin/env bash
# check-catalog.sh — PROVE the binding catalog covers the binding SURFACE.
#
# `bindcheck` validates every binding IN the catalog against the game DLLs, so its "125/125 clean" is a statement about
# the catalog, not about the code. A review on 2026-08-21 measured the gap: ~80 member names were read BY NAME at
# reflection call sites and were NOT catalogued — `FacingAngleOffset` (battle aim), `IdleAudioEvent`,
# `CurrentTechnologicalEraIndex`, `BonesCount` among them, several behind silent catches, where a game rename degrades
# a feature in silence and no guard says a word. The CHANGELOG had claimed the catalog covered "every non-diagnostic
# by-name site"; that was a HAND sweep, so it drifted the moment the next site was written.
#
# This closes the loop mechanically: extract every string literal passed to a by-name reflection accessor in the
# runtime sources, subtract the catalog, subtract an explicit ALLOWLIST (every entry justified), FAIL on anything left.
# Run in the same gate as bindcheck — together they mean "the catalog COVERS the surface AND RESOLVES against the game".
#
# THREE passes (the third since 2026-10-11): 1. the literal inside the reader call, 2. the same in a NESTED call, and
# 3. a name that is NOT a literal at the call — a loop variable over `new[] { … }`, a `static readonly string[]` table,
# a bounded indexed name or a local function forwarding its parameter — traced to literals by tools/find-name-sites.pl. The two
# literal passes had reported "all 383 catalogued" for weeks while `RenderMatFields` fed three functional reads
# (the retexture recovery and the district albedo bind) with names no catalog row held. A name the third pass cannot
# trace to a literal FAILS the gate unless its site is allowlisted below with the reason.
#
#   bash tools/check-catalog.sh [--list]     # --list: print every extracted literal with its sites, then exit 0
set -uo pipefail
cd "$(dirname "$0")/.." || exit 2

# The plugin also compiles the files its project links from editor/ (the yield rules: one source for the plugin and
# the editor's window). Read from the project, so a file linked later is not left out of this check.
LINKED=$(grep -o 'Compile Include="editor\\[A-Za-z0-9_.]*\.cs"' HumankindAssetFramework.csproj | sed -e 's/^Compile Include="editor\\/editor\//' -e 's/"$//')
SRC=$(ls Patches/*.cs Plugin.cs Prober.cs $LINKED 2>/dev/null | grep -v "Patches/GameBinding.cs")
CATALOG=Patches/GameBinding.cs
[ -f "$CATALOG" ] || { echo "[FAIL] $CATALOG not found"; exit 2; }

# ---- ALLOWLIST — a by-name literal that CANNOT be catalogued, each with the reason ----
# `NAME`            : never a game member anywhere (Unity/BCL/shader names).
# `NAME@File.cs`    : a game-shaped name that at THIS file's site(s) is a tolerant probe — the code already tries
#                     several names and copes with all of them missing, so a rename cannot silently break it.
# Adding a line here is a promise. Prefer cataloguing.
ALLOW=$(cat <<'EOF'
x	Unity Vector3/Quaternion component
y	Unity Vector3/Quaternion component
z	Unity Vector3/Quaternion component
w	Unity Quaternion component
name	UnityEngine.Object.name — Unity API, versioned with Unity, not the game
Count	BCL collection member
Item	BCL indexer
get_Item	BCL indexer
min	UnityEngine.Bounds.min
max	UnityEngine.Bounds.max
LoadImage	UnityEngine.ImageConversion
GetTexture	UnityEngine.Material
SetTexture	UnityEngine.Material
mainTexture	UnityEngine.Material
_MainTex	shader property NAME, not a managed member — a shader rename shows up as the smoke test's texture health
Add	BCL collection method
Clear	BCL collection method
TryDequeue	BCL ConcurrentQueue drain (SessionState.ClearerFor)
TryTake	BCL ConcurrentBag drain (SessionState.ClearerFor)
ToString	BCL
Length	BCL array member
Value@Patches/DistrictInject.cs	tolerant probe: the code tries Guid ?? Value ?? guid on an unknown pair type and copes with all three absent
guid@Patches/DistrictInject.cs	tolerant probe: same chain as Value above
# ---- surfaced 2026-08-23 when pass 1 learned to see `AccessTools.Field(x.GetType(), "…")`. Both sit in the DUMPS the
#      catalog already exempts by policy ("the RepoDump matrix/criteria walk, the ground-material colour dump" — see
#      the note at the end of GameBinding.Catalog): DistrictDebug-gated, every read null-tolerant, a rename costs a
#      debug line and not a feature. Site-scoped, so the same names read anywhere else still have to be catalogued.
ContentTypeName@Patches/DistrictInject.Scoped.cs	diagnostics only: DumpMatrices' repo dump, off a Definition whose type is not known statically
OutputEntries@Patches/DistrictInject.Scoped.cs	diagnostics only: DumpGroundColors' atlas walk, read off atlas.GetType() at runtime
databaseMatrices0D@Patches/DistrictInject.Scoped.cs	diagnostics only: DumpMatrices' repo dump (DistrictDebug-gated); surfaced 2026-09-14 when the gate learned to see DumpMatrices( — 1D/2D are catalogued because the district axis READS them
# ---- the GF( family, made visible 2026-08-22 when this gate learned to see it (it had been blind to 16 sites) ----
# GFA( joined it 2026-08-23 (the memoized AccessTools probe). It was added and the gate still said OK — because a
# shape it cannot see is a shape it stops counting, not one it reports. Drilled both ways: a bogus name inside a
# GFA( call passes the un-taught gate and fails the taught one. ANY new accessor helper must be added here.
# ---- 2026-09-14: the FOURTH widening — and the last one done by hand. The 08-01 consolidation folded three local
#      reader copies onto GetMember (`Mem(` in FormationOverride, `FireProbe.Member/Int(` in CombatEventPatch) and 08-23
#      added the typed `MemberBool/…`/`TryMember*` readers; none of the names was ever added below, so 61 sites were
#      invisible and "all 370 catalogued" was hiding StrikerUnit / StrikerArmy / AttackerEmpireIndex / striker /
#      PrimitivePerParticleCount — the fire-on-attack hook had no drift alarm. The list is now HELPERS (one place),
#      and the SELF-CHECK below discovers every `static … Name(object, string …)` helper whose body reaches a reader
#      and FAILS if it is not in HELPERS or NOT_MEMBER_READERS. The next consolidation trips the gate instead of
#      blinding it.

# GF(type, "name") is the district axis's tolerant field probe over a type resolved AT RUNTIME (mat.GetType(),
# voBox.GetType(), a clone's type). The catalog binds member-to-DECLARING-TYPE, and these sites genuinely do not
# know the type statically — so they are allowlisted with the reason rather than faked into the catalog. Every one
# is site-scoped: the same name read anywhere else still has to be catalogued.
# DIAGNOSTIC DUMPS (DistrictDebug-gated, tolerant, never on a render path — a rename degrades a debug line):
visualOutput@Patches/DistrictInject.cs	DumpMatTree diagnostic (DistrictDebug-gated)
layerEntryCount@Patches/DistrictInject.cs	DumpMatTree diagnostic
levelBuildDecalRenderDataEntryIndex@Patches/DistrictInject.cs	DumpMatTree diagnostic
loadedStatus@Patches/DistrictInject.cs	DumpMatTree diagnostic
lodData@Patches/DistrictInject.cs	DumpMatTree diagnostic
meshIndexLod0@Patches/DistrictInject.cs	DumpMatTree diagnostic
meshIndexLod1@Patches/DistrictInject.cs	DumpMatTree diagnostic
useCustomBBox@Patches/DistrictInject.cs	DumpMatTree diagnostic
decalMesh@Patches/DistrictInject.cs	DumpDecalDescriptor diagnostic (DistrictDebug-gated)
elements@Patches/DistrictInject.Scoped.cs	DumpGroundMatchers diagnostic (DistrictDebug-gated)
levelBuildMatchElements@Patches/DistrictInject.Scoped.cs	DumpGroundMatchers diagnostic
Exploitation@Patches/DistrictInject.Scoped.cs	DumpGroundMatchers diagnostic
District@Patches/DistrictInject.Scoped.cs	DumpGroundMatchers diagnostic
emitter@Patches/DistrictInject.Scoped.cs	DumpGroundMatchers diagnostic
# FUNCTIONAL, on a runtime-resolved type. These DO carry silent-degradation risk if the game renames them — the
# `?.` chains simply stop applying. Promoting them to derived catalog bindings (the A6 CachedDerived mechanism,
# anchored on the type that produced the instance) is in docs/Review-Backlog.md; until then the risk is named here
# rather than hidden by a gate that could not see the site at all.
mesh@Patches/DistrictInject.cs	tolerant alternate spelling: every site reads GF(t,"fxMesh") ?? GF(t,"mesh") — fxMesh IS catalogued, this is the fallback
fadeInOutMode@Patches/DistrictInject.cs	functional read on a runtime-resolved material type (clone path); no static declaring type to bind
fadeInOutMode@Patches/DistrictInject.Scoped.cs	same read on the scoped path's recursive material walk (mat.GetType(), depth-limited)
bbox@Patches/DistrictInject.cs	functional read on a runtime-resolved clone type; also read by DumpMatTree in the same file
loadedOutputLayer@Patches/DistrictInject.Scoped.cs	footprint injection writes the cloned output layer through voBox.GetType() — type known only at runtime
loadedOutputLayerGUID@Patches/DistrictInject.Scoped.cs	written beside loadedOutputLayer above, same runtime-resolved box
# ---- surfaced 2026-08-22 by the NESTED-call extraction pass (outer literals were invisible before) ----
# The footprint/mask injection block (Scoped.cs ~1006-1067) clones a visual-output box and its evolver material,
# every type resolved from the instance the game handed back. Same reason as the GF( block above.
visualOutput@Patches/DistrictInject.Scoped.cs	footprint injection, runtime-resolved host/output-layer box
maskedByTerrain@Patches/DistrictInject.Scoped.cs	footprint mask, runtime-resolved decal type
maskTexture@Patches/DistrictInject.Scoped.cs	footprint mask, runtime-resolved decal type
layer0@Patches/DistrictInject.Scoped.cs	footprint mask, runtime-resolved output-layer clone
bboxOverride@Patches/DistrictInject.Scoped.cs	footprint sizing, runtime-resolved clone
defaultSize@Patches/DistrictInject.Scoped.cs	footprint sizing, runtime-resolved clone
loadedEvolverMaterialGuid@Patches/DistrictInject.Scoped.cs	evolver-material clone, runtime-resolved
LocalScale@Patches/DistrictInject.Scoped.cs	evolver-material clone, runtime-resolved
AxeY@Patches/DistrictInject.Scoped.cs	evolver-material clone, runtime-resolved
AxeZ@Patches/DistrictInject.Scoped.cs	evolver-material clone, runtime-resolved
StartSkeletonBoneEntry@Patches/UniversalInject.Pose.cs	read off an element of the engine's skeleton BUFFER (skelBuf.GetValue(id)); the element type is not resolved statically — see Review-Backlog for promoting it to a derived binding
Data@Patches/UniversalInject.ScaleEra.cs	generic collection walker — tries an indexer first, then Data, then gives up; no single game type owns it
definition@Patches/DistrictInject.Scoped.cs	tolerant probe: tries Definition ?? definition on a database matrix and copes with both absent
# ---- surfaced 2026-10-11 by pass 3 (names read through tables and loop variables) ----
AnimationClipCollections@Prober.cs	Prober.RunScan's dev scan counts (no caller today): tolerant, reads an unknown content type
AnimatorOverrideControllers@Prober.cs	Prober.RunScan's dev scan counts (no caller today)
MeshCollections@Prober.cs	Prober.RunScan's dev scan counts (no caller today)
element@Prober.cs	Prober.ResolveRef's tolerant probe chain over an unknown reference type (element / Element / GetElement / ToElement / GetValue / Resolve, copes with all absent)
Element@Prober.cs	Prober.ResolveRef's tolerant probe chain
GetElement@Prober.cs	Prober.ResolveRef's tolerant probe chain
ToElement@Prober.cs	Prober.ResolveRef's tolerant probe chain
GetValue@Prober.cs	Prober.ResolveRef's tolerant probe chain
Resolve@Prober.cs	Prober.ResolveRef's tolerant probe chain
EOF
)

# ---- NAME_ARG_ALLOW: a reader whose member NAME pass 3 cannot trace to a literal (2026-10-11) ----
# `<argument>@File.cs` with the reason. Pass 3 resolves loop variables, tables, constants and forwarded parameters;
# what is left is a name computed at run time. Each line here is a promise that the name is the caller's literal
# by another route, or that a rename cannot silently break the site.
NAME_ARG_ALLOW=$(cat <<'EOF'
k.Item2@Patches/UniversalInject.Reflection.cs	the member cache's key: GetMember's own parameter, forwarded — the callers' literals are passes 1 and 2
parts[i]@Patches/FastMember.cs	one hop of the caller's dotted path ("ObjectSpace.Translation"): pass 1 extracts the literal and splits it on '.'
EOF
)

# ---- HELPERS: every HAF helper that takes a game MEMBER NAME as its string argument (2026-09-14, one place) ----
# The alternation the extractor uses is built from this list. Bare names are word-anchored so `Int(` does not match
# `ToInt32(`; the Harmony/BCL accessor shapes are appended verbatim.
HELPERS="GetMember SetMember GetMemberOrNull CallMethod CachedField ProbeField ProbeMember CachedProp GFA GF Mem Member Int
         MemberBool MemberFloat MemberInt MemberLong MemberUInt TryMemberFloat TryMemberLong TryMemberInt TryMemberUInt TryMemberULong
         BumpIntField SetIntField ScaleTrsTranslation SetFreshElementReference DumpMatrices InvokeNoArg"
# (object, string …) helpers whose body reaches a reader but whose string is NOT a member name. Their own by-name
# literals are inside the body and are extracted directly; only the STRING PARAMETER is exempt. One reason each:
#   log label ............ DumpBoneRests DumpFields DumpNameTables DumpSkinned DumpSelectorElements DumpPlbcTree
#                          RebaseRootIdentity WalkCollection OnPawnAttack (the "how" text of an attack)
#   district name ........ CenterScopedBuilding DumpClipCollections DumpDecalBinding DumpSchematicAtlas GraftFootprint
#                          InjectReactorFootprint KeepDistrictMeshAtStrategicZoom MaybeDumpPawnRig UnmaskPavingDecals
#   substring filter ..... FillMatrixCells ("District/Main" against database names)
#   bone / mesh / event .. SkelHasBone (bone name) RenameBodyMesh (mesh name) PostEventByName (audio event name)
NOT_MEMBER_READERS="DumpBoneRests DumpFields DumpNameTables DumpSkinned DumpSelectorElements DumpPlbcTree RebaseRootIdentity
                    WalkCollection OnPawnAttack CenterScopedBuilding DumpClipCollections DumpDecalBinding DumpSchematicAtlas
                    GraftFootprint InjectReactorFootprint KeepDistrictMeshAtStrategicZoom MaybeDumpPawnRig UnmaskPavingDecals
                    FillMatrixCells SkelHasBone RenameBodyMesh PostEventByName"
HELPER_RE="\\b($(echo $HELPERS | tr ' ' '|'))"
ACCESSORS="${HELPER_RE}|FastMember\.(Getter|Setter)<[^>]*>|AccessTools\.(Field|Property|Method|PropertyGetter|PropertySetter|DeclaredField|DeclaredProperty|DeclaredMethod)|\.Get(Field|Property|Method|Event|Member)|Traverse\.(Field|Property|Method)"

# ---- SELF-CHECK: no by-name reader helper the extractor does not know (2026-09-14) ----
# tools/find-reader-helpers.pl discovers every `static <T> Name(object x, string name, …)` in the runtime sources
# whose WHOLE body calls a reader (GetMember/Mem/Member/TryConvert/CachedMember/CachedField/CachedProp/GF/GFA/
# GetField/GetProperty/GetMethod/AccessTools.*). Each must be in HELPERS or NOT_MEMBER_READERS. Drilled by
# tools/drill-reader-gates.sh (in the gate): a null-guarded multi-line copy of `Mem(` under a new name FAILS here.
UNKNOWN=$(perl tools/find-reader-helpers.pl $SRC \
  | awk -F'\t' -v known=" $HELPERS $NOT_MEMBER_READERS " 'BEGIN{gsub(/[ \t\n]+/," ",known)} index(known, " " $1 " ") == 0 {print}')
if [ -n "$UNKNOWN" ]; then
  echo "[FAIL] by-name reader helper(s) the catalog gate does not know — literals passed through them are NOT being checked:"
  printf '%s\n' "$UNKNOWN" | sed 's/^/  /'
  echo
  echo "Add the name to HELPERS in tools/check-catalog.sh (its string argument is a game member name) or to"
  echo "NOT_MEMBER_READERS with the reason (the string is a label, a bone name, …). A shape this gate cannot see is a"
  echo "shape it silently stops counting — that is how 61 sites went unchecked between 2026-08-01 and 2026-09-14."
  exit 1
fi

# ---- extract: string literals in a by-name reflection call, across the runtime sources ----
# A literal immediately followed by `+` is a CONCATENATED family ("Pose" + i, "BoneRotation" + i): the real member is
# <name>0, which is what the catalog holds, so check that instead of the bare prefix.
extract() {
  # PASS 2 — the NESTED shape, added 2026-08-22. `GetMember(GetMember(x, "Inner"), "Outer")` gave up only "Inner":
  # pass 1 stops at the first `)`, so every OUTER literal in a nested call was invisible. That was not theoretical —
  # `TagAsAbilities` (Combat.cs, read that way and only that way) was missing from the catalog AND from this gate.
  # Deliberately narrow: accessor( identifier( …no nested parens… ), "NAME" — it cannot wander into a neighbouring
  # call on the same line, which a general "allow any )" relaxation would.
  # WIDENED 2026-08-23. Pass 1's accessor list used to stop at HAF's own helpers, so the whole `AccessTools.*` /
  # `.GetField` family was covered only by pass 2 — which gives up at the first `)`. That made
  # `AccessTools.Field(skel.GetType(), "allMeshNames")` invisible, and `x.GetType()` as the first argument is one of
  # the most common shapes in this codebase: 146 sites across 70 distinct names were never being checked, while this
  # script reported "all 331 catalogued". Found by a log line, not by the gate — `allMeshNames` missed 36 times in one
  # session, and typeprobe says no assembly in the game declares it at all.
  grep -onE "(${ACCESSORS})\([A-Za-z_][A-Za-z0-9_.]*\([^()]*\), *\"[A-Za-z_][A-Za-z0-9_.]*\"" $SRC 2>/dev/null \
  | sed -E 's/^([^:]+):([0-9]+):.*"([A-Za-z_][A-Za-z0-9_.]*)"$/\3\t\1:\2/' \
  | awk -F'\t' '{n=split($1,p,"."); for(i=1;i<=n;i++) if (p[i] != "") print p[i] "\t" $2}'
  grep -onE "(${ACCESSORS})\([^)]*?\"[A-Za-z_][A-Za-z0-9_.]*\" *\+?" $SRC 2>/dev/null \
  | sed -E 's/^([^:]+):([0-9]+):.*"([A-Za-z_][A-Za-z0-9_.]*)"( *\+)?$/\3\4\t\1:\2/' \
  | sed -E 's/^([A-Za-z_][A-Za-z0-9_.]*) *\+\t/\10\t/' \
  | awk -F'\t' '{n=split($1,p,"."); for(i=1;i<=n;i++) if (p[i] != "") print p[i] "\t" $2}'
}

# ---- PASS 3: the name is not a literal at the call (2026-10-11) ----
# tools/find-name-sites.pl prints `<name>\t<file:line>` for every literal a table / loop variable / forwarding
# function carries into a reader, and `UNRESOLVED\t<arg>\t<file:line>\t<function>` for a name it cannot trace.
# The resolved names join the literal sites below; an unresolved one not in NAME_ARG_ALLOW fails the gate — after the
# catalog comparison has printed, so one run names everything that is wrong.
NAMESITES=$(perl tools/find-name-sites.pl --helpers "$HELPERS" --known "$NOT_MEMBER_READERS" $SRC)
UNRESOLVED=$(printf '%s\n' "$NAMESITES" | awk -F'\t' '$1 == "UNRESOLVED"' \
  | awk -F'\t' -v allow="$(printf '%s\n' "$NAME_ARG_ALLOW" | cut -f1)" 'BEGIN{n=split(allow,rows,"\n"); for(i=1;i<=n;i++) ok[rows[i]]=1}
                                                                       { split($3,s,":"); if (!(($2 "@" s[1]) in ok)) print $2 "\t" $3 "\t" $4 }')

SITES=$( { extract; printf '%s\n' "$NAMESITES" | awk -F'\t' '$1 != "UNRESOLVED" && NF >= 2 {n=split($1,p,"."); for(i=1;i<=n;i++) if(p[i] != "") print p[i] "\t" $2}'; } | sort -u)
[ -n "$SITES" ] || { echo "[FAIL] extracted 0 by-name literals — the extraction regex broke (were the accessors renamed?)"; exit 2; }

if [ "${1:-}" = "--list" ]; then
  echo "$SITES" | awk -F'\t' '{a[$1]=a[$1]" "$2} END{for(k in a) print k a[k]}' | sort
  exit 0
fi

# ---- TYPE RESOLUTION must go through GameBinding (2026-08-23) ----
# AccessTools.TypeByName memoises NOTHING. Measured on this box: 1,032 ns on a HIT, and 7.85 MILLISECONDS on a MISS —
# every single call, forever. GameBinding.Cached is 19 ns on the hit and re-resolves a miss in 13.7 µs. The damage is
# worst exactly where the code looks most careful: a `?? TypeByName(other)` fallback chain spends a FULL miss on each
# probe that is MEANT to fail, and a lookup that never resolves (a game rename) turns into a permanent per-call stall
# with no exception and no log line — SchematicVis() was re-probing two types on every call and would have paid
# 15.7 ms a call, every 10 frames, if either name ever broke.
# So: no raw TypeByName outside the catalog. It also keeps the promise GameBinding.cs makes in its own header — that
# it is the ONE place each game type NAME lives — which a call-site literal quietly breaks.
RAWTBN=$(grep -nE '(HarmonyLib\.)?AccessTools\.TypeByName *\(' $SRC 2>/dev/null | grep -vE '^\s*[^:]+:[0-9]+: *(//|\*|/\*)' | grep -vE ':[0-9]+:.*//.*AccessTools\.TypeByName' || true)
if [ -n "$RAWTBN" ]; then
  echo "[FAIL] raw AccessTools.TypeByName at $(printf '%s\n' "$RAWTBN" | grep -c .) call site(s) outside Patches/GameBinding.cs:"
  printf '%s\n' "$RAWTBN" | sed 's/^/  /'
  echo
  echo "A MISS costs 7.85 ms and repeats on every call — a renamed type becomes a silent per-frame stall, not a"
  echo "graceful degradation. Add an accessor to Patches/GameBinding.cs and call it, or for a name computed at"
  echo "runtime call GameBinding.Cached(name) directly (it takes fallbacks: Cached(primary, alt1, alt2))."
  exit 1
fi

CAT=$(grep -oE '"[A-Za-z_][A-Za-z0-9_.+`]*"' "$CATALOG" | tr -d '"' | awk -F'.' '{print $NF}' | sort -u)
GLOBAL_ALLOW=$(printf '%s\n' "$ALLOW" | cut -f1 | grep -v '@' | sort -u)
SITE_ALLOW=$(printf '%s\n' "$ALLOW" | cut -f1 | grep '@' | sort -u)

# drop site-allowlisted (name@file) occurrences, then names that are catalogued or globally allowlisted
FILTERED=$(echo "$SITES" | awk -F'\t' -v sa="$SITE_ALLOW" 'BEGIN{n=split(sa,rows,"\n"); for(i=1;i<=n;i++){split(rows[i],p,"@"); key[p[1]"|"p[2]]=1}}
                                                          { split($2,s,":"); if (!((($1)"|"(s[1])) in key)) print }')
MISSING=$(echo "$FILTERED" | awk -F'\t' '{a[$1]=a[$1]" "$2} END{for(k in a) print k "\t" a[k]}' | sort \
          | join -t$'\t' -v1 - <(printf '%s\n' "$CAT") \
          | join -t$'\t' -v1 - <(printf '%s\n' "$GLOBAL_ALLOW"))

n=$(printf '%s' "$MISSING" | grep -c . || true)
u=$(printf '%s' "$UNRESOLVED" | grep -c . || true)
total=$(echo "$SITES" | cut -f1 | sort -u | wc -l)
if [ "$n" -eq 0 ] && [ "$u" -eq 0 ]; then
  echo "catalog surface: OK — all $total by-name literal(s) at reflection sites are catalogued or allowlisted."
  exit 0
fi
if [ "$n" -gt 0 ]; then
  echo "[FAIL] $n by-name member(s) read at a reflection site are NOT in the GameBinding catalog (of $total):"
  printf '%s\n' "$MISSING" | sed 's/^/  /'
  echo
  echo "Each is a game rename that would degrade a feature SILENTLY. Add it to the catalog with its declaring type"
  echo "(bindcheck then validates it against the DLLs — use 'typeprobe --exact <name>' to find the owner), or, if it is"
  echo "not a bindable game member, allowlist it in this script WITH the reason."
fi
if [ "$u" -gt 0 ]; then
  echo "[FAIL] $u reader call(s) whose member NAME pass 3 cannot trace to a literal (argument, site, enclosing function):"
  printf '%s\n' "$UNRESOLVED" | sed 's/^/  /'
  echo
  echo "A name the gate cannot see is a name it cannot check. Read the member through a literal, a \`new[] { … }\`"
  echo "loop, a \`static readonly string[]\` table or a forwarding function pass 3 can follow — or, if the name is"
  echo "genuinely computed at run time, allowlist \`<argument>@<file>\` in NAME_ARG_ALLOW WITH the reason."
fi
exit 1
