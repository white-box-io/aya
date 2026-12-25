// What the glass looks like, light or dark: a soft shadow, the vivid blur, a sheen and a lit rim.
// Every layer follows the same width, height and radius values, so one spring moves them all.
// Sizes are CSS pixels.

use windows::core::{Interface, Result, HSTRING};
use windows::UI::Color;
use windows::UI::Composition::{
    CompositionBorderMode, CompositionBrush, CompositionPropertySet, CompositionRoundedRectangleGeometry,
    CompositionShapeCollection, Compositor, ContainerVisual,
};
use windows_numerics::Vector2;

use crate::glass_tint::{self, Tint};

pub const CANVAS_WIDTH: f32 = 460.0;
pub const CANVAS_HEIGHT: f32 = 460.0;
/// Where the pill starts inside the canvas; the room above is for its shadow.
pub const PILL_TOP: f32 = 24.0;

const SHADOW_LAYERS: u32 = 9;
const SHADOW_SPREAD: f32 = 1.8;
const SHADOW_DROP: f32 = 5.0;
/// Thin rings of light just inside the rim, fading inward: the curved edge of thick glass.
const BEVEL_RINGS: u8 = 5;

pub struct Look {
    tint: Tint,
    shadow: Color,
    edge: Color,
    sheen: [Color; 2],
    rim: [Color; 4],
    bevel: u8,
}

pub const LIGHT: Look = Look {
    tint: glass_tint::LIGHT,
    shadow: ink(3),
    edge: ink(34),
    sheen: [white(70), white(0)],
    rim: [white(255), white(110), white(90), white(235)],
    bevel: 90,
};

pub const DARK: Look = Look {
    tint: glass_tint::DARK,
    // A shadow only looks like dirt on a dark screen; the brighter rim separates the glass instead.
    shadow: white(0),
    edge: Color { A: 36, R: 0, G: 0, B: 0 },
    sheen: [white(22), white(6)],
    rim: [white(190), white(60), white(45), white(140)],
    bevel: 34,
};

const fn white(alpha: u8) -> Color {
    Color { A: alpha, R: 255, G: 255, B: 255 }
}

const fn ink(alpha: u8) -> Color {
    Color { A: alpha, R: 10, G: 24, B: 50 }
}

pub fn build(compositor: &Compositor, motion: &CompositionPropertySet, look: &Look) -> Result<ContainerVisual> {
    let canvas = Vector2 { X: CANVAS_WIDTH, Y: CANVAS_HEIGHT };
    let layers = compositor.CreateContainerVisual()?;
    layers.SetSize(canvas)?;

    let shadow = compositor.CreateShapeVisual()?;
    shadow.SetSize(canvas)?;
    for layer in 0..SHADOW_LAYERS {
        let shape = pill_shape(compositor, motion, layer as f32 * SHADOW_SPREAD, SHADOW_DROP)?;
        fill(compositor, &shadow.Shapes()?, &shape, &solid(compositor, look.shadow)?)?;
    }

    let blur = compositor.CreateSpriteVisual()?;
    blur.SetSize(canvas)?;
    blur.SetBrush(&glass_tint::brush(compositor, &compositor.CreateHostBackdropBrush()?, &look.tint)?)?;
    // Soft borders smooth the curve; the hair of inset tucks the blur under the rim.
    blur.SetBorderMode(CompositionBorderMode::Soft)?;
    let blur_shape = pill_shape(compositor, motion, -0.4, 0.0)?;
    blur.SetClip(&compositor.CreateGeometricClipWithGeometry(&blur_shape)?)?;

    let surface = compositor.CreateShapeVisual()?;
    surface.SetSize(canvas)?;
    let shapes = surface.Shapes()?;
    fill(compositor, &shapes, &pill_shape(compositor, motion, 0.0, 0.0)?, &gradient(compositor, &look.sheen, 0.0)?)?;
    for ring in 1..=BEVEL_RINGS {
        let strength = look.bevel / (ring + 1);
        let light = gradient(compositor, &[white(strength), white(strength / 5), white(strength * 2 / 3)], 0.15)?;
        outline(compositor, &shapes, &pill_shape(compositor, motion, -1.0 - ring as f32, 0.0)?, &light, 1.0)?;
    }
    outline(compositor, &shapes, &pill_shape(compositor, motion, 0.3, 0.0)?, &solid(compositor, look.edge)?, 1.0)?;
    outline(compositor, &shapes, &pill_shape(compositor, motion, -0.75, 0.0)?, &gradient(compositor, &look.rim, 0.15)?, 1.3)?;

    let children = layers.Children()?;
    children.InsertAtTop(&shadow)?;
    children.InsertAtTop(&blur)?;
    children.InsertAtTop(&surface)?;
    Ok(layers)
}

// The pill, grown by `grow` on every side and moved down by `drop`, centred in the canvas.
fn pill_shape(
    compositor: &Compositor,
    motion: &CompositionPropertySet,
    grow: f32,
    drop: f32,
) -> Result<CompositionRoundedRectangleGeometry> {
    let geometry = compositor.CreateRoundedRectangleGeometry()?;
    let follow = |property: &str, expression: &str| -> Result<()> {
        let animation = compositor.CreateExpressionAnimationWithExpression(&HSTRING::from(expression))?;
        animation.SetReferenceParameter(&HSTRING::from("pill"), motion)?;
        for (name, value) in [("grow", grow), ("drop", drop), ("canvas", CANVAS_WIDTH), ("top", PILL_TOP)] {
            animation.SetScalarParameter(&HSTRING::from(name), value)?;
        }
        geometry.StartAnimation(&HSTRING::from(property), &animation)
    };
    follow("Size", "Vector2(pill.width + grow * 2, pill.height + grow * 2)")?;
    follow("Offset", "Vector2((canvas - pill.width) / 2 - grow, top - grow + drop)")?;
    follow("CornerRadius", "Vector2(Min(pill.radius, pill.height / 2) + grow, Min(pill.radius, pill.height / 2) + grow)")?;
    Ok(geometry)
}

fn fill(
    compositor: &Compositor,
    shapes: &CompositionShapeCollection,
    geometry: &CompositionRoundedRectangleGeometry,
    brush: &CompositionBrush,
) -> Result<()> {
    let shape = compositor.CreateSpriteShapeWithGeometry(geometry)?;
    shape.SetFillBrush(brush)?;
    shapes.Append(&shape)
}

fn outline(
    compositor: &Compositor,
    shapes: &CompositionShapeCollection,
    geometry: &CompositionRoundedRectangleGeometry,
    brush: &CompositionBrush,
    thickness: f32,
) -> Result<()> {
    let shape = compositor.CreateSpriteShapeWithGeometry(geometry)?;
    shape.SetStrokeBrush(brush)?;
    shape.SetStrokeThickness(thickness)?;
    shapes.Append(&shape)
}

fn solid(compositor: &Compositor, color: Color) -> Result<CompositionBrush> {
    compositor.CreateColorBrushWithColor(color)?.cast()
}

// Evenly spaced colours from top to bottom. A tilt moves the light towards the top left.
fn gradient(compositor: &Compositor, colors: &[Color], tilt: f32) -> Result<CompositionBrush> {
    let brush = compositor.CreateLinearGradientBrush()?;
    brush.SetStartPoint(Vector2 { X: 0.5 - tilt, Y: 0.0 })?;
    brush.SetEndPoint(Vector2 { X: 0.5 + tilt, Y: 1.0 })?;
    let last = (colors.len() - 1) as f32;
    for (index, color) in colors.iter().enumerate() {
        let stop = compositor.CreateColorGradientStopWithOffsetAndColor(index as f32 / last, *color)?;
        brush.ColorStops()?.Append(&stop)?;
    }
    brush.cast()
}
