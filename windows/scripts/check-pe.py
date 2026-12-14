#!/usr/bin/env python3
"""Checks a published Movez.exe is a Windows GUI executable for the expected architecture.

Building on the Mac is what makes this check necessary: before .NET 8 an exe built off Windows got
the console subsystem (a stray console window) and no version or icon resources, and the build
still succeeded. So this reads the PE header itself, with the standard library only, and requires
the machine type, subsystem 2 (Windows GUI) and an RT_VERSION resource. It prints one line and
exits non-zero when any requirement fails.

Usage: python3 -I windows/scripts/check-pe.py <exe> <x64|arm64>
"""
import struct
import sys

MACHINES = {"x64": 0x8664, "arm64": 0xAA64}
SUBSYSTEM_WINDOWS_GUI = 2
RT_GROUP_ICON = 14
RT_VERSION = 16
RESOURCE_DIRECTORY = 2


class PEError(Exception):
    pass


def read_pe(data):
    """Returns (machine, subsystem, top-level resource type ids)."""
    if data[:2] != b"MZ":
        raise PEError("no MZ header")
    pe_offset = struct.unpack_from("<I", data, 0x3C)[0]
    if data[pe_offset:pe_offset + 4] != b"PE\0\0":
        raise PEError("no PE signature")
    coff = pe_offset + 4
    machine, section_count = struct.unpack_from("<HH", data, coff)
    optional_size = struct.unpack_from("<H", data, coff + 16)[0]
    optional = coff + 20
    magic = struct.unpack_from("<H", data, optional)[0]
    if magic == 0x20B:
        directories = optional + 112
        rva_count = struct.unpack_from("<I", data, optional + 108)[0]
    elif magic == 0x10B:
        directories = optional + 96
        rva_count = struct.unpack_from("<I", data, optional + 92)[0]
    else:
        raise PEError(f"unknown optional header magic 0x{magic:X}")
    subsystem = struct.unpack_from("<H", data, optional + 68)[0]

    sections = []
    table = optional + optional_size
    for index in range(section_count):
        entry = table + 40 * index
        virtual_size, virtual_address, raw_size, raw_pointer = struct.unpack_from("<IIII", data, entry + 8)
        sections.append((virtual_address, max(virtual_size, raw_size), raw_pointer))

    def file_offset(rva):
        for virtual_address, size, raw_pointer in sections:
            if virtual_address <= rva < virtual_address + size:
                return raw_pointer + rva - virtual_address
        raise PEError(f"RVA 0x{rva:X} is in no section")

    types = {}
    if rva_count > RESOURCE_DIRECTORY:
        resource_rva, resource_size = struct.unpack_from("<II", data, directories + 8 * RESOURCE_DIRECTORY)
        if resource_rva and resource_size:
            root = file_offset(resource_rva)

            def entries(directory):
                named, ids = struct.unpack_from("<HH", data, directory + 12)
                for index in range(named + ids):
                    yield struct.unpack_from("<II", data, directory + 16 + 8 * index)

            def first_leaf(target):
                # Follow the first entry of each level (name, then language) down to the data.
                while target & 0x80000000:
                    target = next(entries(root + (target & 0x7FFFFFFF)))[1]
                data_rva, data_size = struct.unpack_from("<II", data, root + target)
                start = file_offset(data_rva)
                return data[start:start + data_size]

            for name, target in entries(root):
                if not name & 0x80000000:
                    types[name] = target
            if RT_VERSION in types:
                types[RT_VERSION] = first_leaf(types[RT_VERSION])
    return machine, subsystem, types


def version_string(block, key):
    """Finds a StringFileInfo value, e.g. ProductName, in a raw VS_VERSION_INFO block."""
    needle = (key + "\0").encode("utf-16-le")
    index = block.find(needle)
    if index < 0:
        return None
    start = index + len(needle)
    start += (4 - start % 4) % 4
    end = block.find(b"\0\0", start)
    while end > 0 and (end - start) % 2:
        end = block.find(b"\0\0", end + 1)
    return block[start:end].decode("utf-16-le") if end > start else None


def main(argv):
    if len(argv) != 3 or argv[2] not in MACHINES:
        sys.stderr.write("usage: check-pe.py <exe> <x64|arm64>\n")
        return 2
    path, arch = argv[1], argv[2]
    try:
        with open(path, "rb") as handle:
            machine, subsystem, types = read_pe(handle.read())
    except (OSError, PEError, struct.error) as error:
        sys.stdout.write(f"check-pe: {path} FAIL ({error})\n")
        return 1

    version = RT_VERSION in types
    icon = RT_GROUP_ICON in types
    product = version_string(types[RT_VERSION], "ProductName") if version else None
    ok = machine == MACHINES[arch] and subsystem == SUBSYSTEM_WINDOWS_GUI and version
    sys.stdout.write(
        f"check-pe: {path} {'OK' if ok else 'FAIL'} arch={arch} machine=0x{machine:04X} "
        f"subsystem={subsystem} version={'yes' if version else 'no'} product={product or '-'} "
        f"icon={'yes' if icon else 'no'}\n"
    )
    return 0 if ok else 1


if __name__ == "__main__":
    sys.exit(main(sys.argv))
