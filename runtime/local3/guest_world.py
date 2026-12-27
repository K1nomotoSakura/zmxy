"""Co-op AVM2 changes for the bundled game. Never write the source SWF."""
from hashlib import sha256
import boss_drop

# Equal length edits retain exception tables, scope depths and branch offsets.
# Replace callproperty step, pop with pop(receiver) for wave and gate timers.
# BaseMonster.step still advances movement, collisions and native animation.
# Only a zero delta is allowed into reduceHp: the mirror sets confirmed HP
# first, then calls reduceHp(0) for native HP bars and one-shot death scripts.
_EDITS = (
    (230736, '620bf0b904 46490029', '620bf0b904 29020202'),
    (230788, 'd1f0be04 46490029', 'd1f0be04 29020202'),
    # The seasonal level callback must not independently roll a second spawn.
    (409088, '46220329', '29292929'),
    # Stage 1-1 also generates birds from two independent level callbacks.
    # Discard receiver and three arguments; retain the unrelated boss binding.
    (454075, '462b0329', '29292929'),
    (454417, '462b0329', '29292929'),
    (583274, 'd030f101 d0f0eb01463a0029 47', 'd030f101 0202020202020202 47'),
    (587630, 'ef0196020100ef01240200', 'd1 12010000 47 0202020202'),
)


def prepare(data, guest=False):
    if sha256(data).hexdigest() != boss_drop.BUILD:
        raise ValueError('Unsupported gamefile.swf build')
    out = bytearray(data if guest else boss_drop.apply(data))
    # The native loader only requests nianv1040 for stage 57 (and 47).
    # Early stages also randomly spawn Monster188, which needs Monster155Sprite
    # from this SWF. Include earlier stages via <= instead of ==, retaining the
    # game's own cache, deduplication and bitmap registration on both peers.
    assets = ((2182930, '2439ab122a0000', '2439ae122a0000'),)
    for offset, before, after in assets + (_EDITS if guest else ()):
        original, replacement = bytes.fromhex(before), bytes.fromhex(after)
        end = offset + len(original)
        if len(original) != len(replacement) or out[offset:end] != original:
            raise ValueError('Unexpected guest method at %d' % offset)
        out[offset:end] = replacement
    return bytes(out)
