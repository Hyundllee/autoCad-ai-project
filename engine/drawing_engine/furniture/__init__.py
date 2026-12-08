"""가구 종류 등록부. 새 가구를 추가하면 여기에 이름을 등록한다."""
from . import builtin_wardrobe, hinged_wardrobe

TYPES = {
    "builtin_wardrobe": builtin_wardrobe.build,   # 붙박이장
    "hinged_wardrobe": hinged_wardrobe.build,     # 여닫이장
}
