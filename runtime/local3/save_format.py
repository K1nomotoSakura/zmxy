"""Validate Ruffle's SOL/AMF3 save without executing or rewriting game data."""
import base64
import binascii
import struct


class AMF3:
    def __init__(self, data, offset):
        self.data, self.pos = data, offset
        self.strings, self.objects, self.traits = [], [], []
        self.nodes = 0

    def take(self, count):
        if count < 0 or self.pos + count > len(self.data):
            raise ValueError('Truncated save data')
        result = self.data[self.pos:self.pos + count]
        self.pos += count
        return result

    def uint29(self):
        result = 0
        for _ in range(3):
            byte = self.take(1)[0]
            result = (result << 7) | (byte & 127)
            if byte < 128:
                return result
        return (result << 8) | self.take(1)[0]

    def reference(self, values, index):
        if index >= len(values):
            raise ValueError('Invalid save reference')
        return values[index]

    def string(self):
        header = self.uint29()
        if not header & 1:
            return self.reference(self.strings, header >> 1)
        value = self.take(header >> 1).decode('utf-8')
        if value:
            self.strings.append(value)
        return value

    def value(self, depth=0):
        self.nodes += 1
        if depth > 200 or self.nodes > 500000:
            raise ValueError('Save data exceeds structural limits')
        kind = self.take(1)[0]
        if kind in (0, 1): return None
        if kind in (2, 3): return kind == 3
        if kind == 4:
            value = self.uint29()
            return value - 0x20000000 if value & 0x10000000 else value
        if kind == 5: return struct.unpack('>d', self.take(8))[0]
        if kind == 6: return self.string()
        if kind not in (7, 8, 9, 10, 11, 12):
            raise ValueError('Unsupported AMF save type')
        header = self.uint29()
        if not header & 1:
            return self.reference(self.objects, header >> 1)
        if kind in (7, 11, 12):
            value = self.take(header >> 1)
            self.objects.append(value)
            return value
        if kind == 8:
            value = struct.unpack('>d', self.take(8))[0]
            self.objects.append(value)
            return value
        value = {}
        if kind == 9:
            self.objects.append(value)
            while True:
                key = self.string()
                if not key: break
                value[key] = self.value(depth + 1)
            for index in range(header >> 1):
                value[index] = self.value(depth + 1)
            return value
        if header & 2:
            if header & 4:
                raise ValueError('Externalizable save objects are not supported')
            self.string()  # class name
            names = [self.string() for _ in range(header >> 4)]
            traits = (bool(header & 8), names)
            self.traits.append(traits)
        else:
            traits = self.reference(self.traits, header >> 2)
        self.objects.append(value)
        dynamic, names = traits
        for key in names:
            value[key] = self.value(depth + 1)
        if dynamic:
            while True:
                key = self.string()
                if not key: break
                value[key] = self.value(depth + 1)
        return value


def validate_backup(backup):
    try:
        if backup.get('version') != 1 or not isinstance(backup.get('storage'), dict):
            raise ValueError('Invalid backup format')
        matches = [value for key, value in backup['storage'].items()
                   if key.endswith('//zmxy3_offline_v1')]
        if len(matches) != 1:
            raise ValueError('Expected one game save')
        data = base64.b64decode(matches[0], validate=True)
        reader = AMF3(data, 0)
        if reader.take(2) != b'\x00\xbf': raise ValueError('Invalid SOL signature')
        if struct.unpack('>I', reader.take(4))[0] != len(data) - 6:
            raise ValueError('Save length mismatch')
        if reader.take(10) != b'TCSO\x00\x04\x00\x00\x00\x00': raise ValueError('Invalid SOL header')
        name = reader.take(struct.unpack('>H', reader.take(2))[0])
        if name != b'zmxy3_offline_v1': raise ValueError('Incorrect game save name')
        if reader.take(4) != b'\x00\x00\x00\x03': raise ValueError('Expected AMF3 save')
        root = {}
        while reader.pos < len(data):
            key = reader.string()
            if not key: raise ValueError('Invalid root property')
            root[key] = reader.value()
            if reader.take(1) != b'\x00': raise ValueError('Invalid SOL property terminator')
        slots = root.get('slots')
        if not isinstance(slots, dict): raise ValueError('Missing game save slots')
        for item in slots.values():
            if not isinstance(item, dict) or type(item.get('index')) is not int or not 0 <= item['index'] <= 7:
                raise ValueError('Invalid save slot')
            if not isinstance(item.get('data'), dict) or not isinstance(item.get('title'), str):
                raise ValueError('Invalid slot payload')
    except (binascii.Error, UnicodeError, TypeError, AttributeError, RecursionError) as error:
        raise ValueError('Unreadable game backup') from error
