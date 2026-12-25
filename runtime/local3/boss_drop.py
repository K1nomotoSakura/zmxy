"""Optional in-memory adjustment to BaseMonster.fallEquip in the bundled build."""
from hashlib import sha256
from pathlib import Path

ORIGINAL = Path(__file__).resolve().parents[2] / 'data' / 'boss-drop.txt'
BUILD = '7d73c29c0f5b9f8e9e2d63448d441e46cb770fc452c178eb29d4ed3cd0ffc8a9'
# Replace two diagnostic trace statements, leaving the random roll and pick intact.
TRACE = bytes.fromhex('60b40164f0d6082cfb02620ba041012960b40164f0d7082cfc02d066186621668d02a0410129')
ROLL = bytes.fromhex('6047f0d808464800464900620bae12650100')
# AVM2 local 11 is the final drop rate. Guard isBoss, rate > 0 and non-empty fallList.
PATCH = bytes.fromhex(
    'd06605 12190000 '             # if !this.isBoss skip 25
    '620b2400 16110000 '           # if rate <= 0 skip 17
    'd066186621668d02 12050000 '   # if !this._anti.fallList.length skip 5
    '240175630b'                   # rate = 1.0
).ljust(len(TRACE), b'\x02')

def apply(data):
    if (ORIGINAL.exists() and ORIGINAL.read_bytes().strip() == b'0') or sha256(data).hexdigest() != BUILD:
        return data
    if len(PATCH) != len(TRACE) or data.count(TRACE + ROLL) != 1:
        raise ValueError('Unexpected BaseMonster.fallEquip layout')
    return data.replace(TRACE + ROLL, PATCH + ROLL)
