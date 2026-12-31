class_name Sprites
extends RefCounted
# 圖都在 sprites/，由 art/rust_wall.blend 算出來。動畫橫排 8 格，格與格之間空 2 像素。

const TABLE: Dictionary = preload('res://sprites/sprites.json').data
static var _loaded := {}


static func sheet(id: String) -> Texture2D:
	if not _loaded.has(id):
		_loaded[id] = load('res://sprites/%s.png' % id)
	return _loaded[id]


# 把一格畫在 (x, y)，這一點是圖的原點，多半是腳底中間
static func put(on: CanvasItem, id: String, x: float, y: float, frame := 0, flip := false, tint := Color.WHITE) -> void:
	var t: Array = TABLE[id]
	var from := Rect2(posmod(frame, int(t[2])) * (t[0] + 2), 0, t[0], t[1])
	on.draw_set_transform(Vector2(roundf(x), roundf(y)), 0, Vector2(-1 if flip else 1, 1))
	on.draw_texture_rect_region(sheet(id), Rect2(-t[3], t[4] - t[1], t[0], t[1]), from, tint)
	on.draw_set_transform(Vector2.ZERO)


# 不看原點，直接從左上角畫一塊
static func region(on: CanvasItem, id: String, x: float, y: float, from: Rect2, tint := Color.WHITE) -> void:
	on.draw_texture_rect_region(sheet(id), Rect2(Vector2(x, y), from.size), from, tint)


static func dot(on: CanvasItem, x: float, y: float, w: float, h: float, color: Color) -> void:
	on.draw_rect(Rect2(roundf(x), roundf(y), roundf(w), roundf(h)), color)


# 一格一格點出來的直線，才不會有半格的邊
static func line(on: CanvasItem, x1: float, y1: float, x2: float, y2: float, color: Color, wide := 1) -> void:
	var n := maxi(1, int(maxf(absf(x2 - x1), absf(y2 - y1))))
	for i in n + 1:
		dot(on, lerpf(x1, x2, float(i) / n), lerpf(y1, y2, float(i) / n), wide, wide, color)
