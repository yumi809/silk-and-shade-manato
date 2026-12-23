"""Separate full-resolution mip levels from the WebGL startup scene."""
import struct

import UnityPy


def split_bundle(source, levels):
    bundle, = UnityPy.load(source).files.values()
    quality, = (obj.read() for obj in bundle.get_objects() if obj.type.name == "QualitySettings")
    if quality.m_QualitySettings[quality.m_CurrentQuality].textureQuality != 1:
        raise ValueError("Recheck mip packing: expected WebGL half-resolution textures")
    for obj in bundle.get_objects():
        if obj.type.name != "Texture2D":
            continue
        texture = obj.read()
        main = texture.m_Name == "MainTex" and texture.m_Width == 2048
        if not main and texture.m_Name not in {"LightMapTex", "Cloud", "Cloud02", "Star", "Fiber"}:
            continue
        # WebGL already skips the largest level. Remove it from transport and
        # exempt the remaining chain from being halved a second time on upload.
        width, height = texture.m_Width, texture.m_Height
        if (width != height or width not in (512, 1024, 2048) or texture.m_TextureFormat != 4
                or texture.m_IgnoreMasterTextureLimit is not False or texture.m_StreamingMipmaps
                or texture.m_MipCount != width.bit_length() or texture.m_StreamData.size
                or len(texture.image_data) != (4 * width * width - 1) // 3 * 4):
            raise ValueError("Unexpected RGBA32 mip chain for " + texture.m_Name)
        texture.m_IgnoreMasterTextureLimit = True
        texture.image_data = texture.image_data[width * height * 4:]
        width //= 2
        if main:
            texture.m_Name = f"ViewerMip-{obj.path_id}"
            key = f"{texture.m_Name}-{width}"
            if key in levels:
                raise ValueError("Duplicate mip key " + key)
            size = width * width * 4
            levels[key] = texture.image_data[:size]
            texture.image_data = texture.image_data[size:]
            width //= 2
            texture.m_IsReadable = True
        texture.m_CompleteImageSize = len(texture.image_data)
        texture.m_Width = texture.m_Height = width
        texture.m_MipCount = width.bit_length()
        texture.save()
    if not levels:
        raise ValueError("No main textures found, check the Unity export")
    return bundle.save(packer="lz4")


def split_viewer_data(source):
    # UnityWebData directory entries hold absolute offsets. Preserve all other files.
    end, = struct.unpack_from("<I", source, 16)
    header = bytearray(source[:end])
    payload = bytearray()
    levels = {}
    pos, found = 20, False
    while pos < end:
        offset, size, length = struct.unpack_from("<III", source, pos)
        name = source[pos + 12:pos + 12 + length]
        chunk = source[offset:offset + size]
        if len(chunk) != size:
            raise ValueError("Truncated UnityWebData entry")
        if name == b"data.unity3d":
            chunk = split_bundle(chunk, levels)
            found = True
        struct.pack_into("<II", header, pos, end + len(payload), len(chunk))
        payload.extend(chunk)
        pos += 12 + length
    if pos != end or not found:
        raise ValueError("Invalid UnityWebData directory")
    return bytes(header + payload), levels
