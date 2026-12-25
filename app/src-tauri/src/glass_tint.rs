// The colour treatment of the glass: makes the blurred background more vivid, then lifts it
// towards light or dark so text stays readable. One Direct2D colour matrix does both.

use windows::core::{implement, Interface, Result, GUID, HSTRING, PCWSTR};
use windows::Foundation::{IPropertyValue, PropertyValue};
use windows::Graphics::Effects::{
    IGraphicsEffect, IGraphicsEffectSource, IGraphicsEffectSource_Impl, IGraphicsEffect_Impl,
};
use windows::Win32::Foundation::{E_BOUNDS, E_NOTIMPL};
use windows::Win32::System::WinRT::Graphics::Direct2D::{
    IGraphicsEffectD2D1Interop, IGraphicsEffectD2D1Interop_Impl, GRAPHICS_EFFECT_PROPERTY_MAPPING,
};
use windows::UI::Composition::{
    CompositionBackdropBrush, CompositionEffectBrush, CompositionEffectSourceParameter, Compositor,
};

const COLOR_MATRIX_EFFECT: GUID = GUID::from_u128(0x921f03d6_641c_47df_852d_b4bb6153ae11);
const PREMULTIPLIED_ALPHA: u32 = 1;
const BRIGHTNESS_WEIGHTS: [f32; 3] = [0.213, 0.715, 0.072];

pub struct Tint {
    pub saturation: f32,
    /// How much of the background stays visible, 0 to 1.
    pub strength: f32,
    /// Added red, green and blue.
    pub lift: [f32; 3],
}

pub const LIGHT: Tint = Tint { saturation: 1.8, strength: 0.42, lift: [0.58, 0.58, 0.58] };
pub const DARK: Tint = Tint { saturation: 1.7, strength: 0.55, lift: [0.09, 0.092, 0.105] };

pub fn brush(compositor: &Compositor, backdrop: &CompositionBackdropBrush, tint: &Tint) -> Result<CompositionEffectBrush> {
    let source = CompositionEffectSourceParameter::Create(&HSTRING::from("backdrop"))?;
    let effect: IGraphicsEffect = ColorMatrix { matrix: matrix(tint), source: source.cast()? }.into();
    let brush = compositor.CreateEffectFactory(&effect)?.CreateBrush()?;
    brush.SetSourceParameter(&HSTRING::from("backdrop"), backdrop)?;
    Ok(brush)
}

// Rows are the input red, green, blue, alpha and a constant; columns are the output channels.
fn matrix(tint: &Tint) -> [f32; 20] {
    let mut matrix = [0.0; 20];
    for input in 0..3 {
        for output in 0..3 {
            let own_colour = if input == output { tint.saturation } else { 0.0 };
            let shared_grey = BRIGHTNESS_WEIGHTS[input] * (1.0 - tint.saturation);
            matrix[input * 4 + output] = (own_colour + shared_grey) * tint.strength;
        }
    }
    matrix[15] = 1.0;
    matrix[16..19].copy_from_slice(&tint.lift);
    matrix
}

#[implement(IGraphicsEffect, IGraphicsEffectSource, IGraphicsEffectD2D1Interop)]
struct ColorMatrix {
    matrix: [f32; 20],
    source: IGraphicsEffectSource,
}

impl IGraphicsEffectSource_Impl for ColorMatrix_Impl {}

impl IGraphicsEffect_Impl for ColorMatrix_Impl {
    fn Name(&self) -> Result<HSTRING> {
        Ok(HSTRING::from("tint"))
    }

    fn SetName(&self, _name: &HSTRING) -> Result<()> {
        Ok(())
    }
}

impl IGraphicsEffectD2D1Interop_Impl for ColorMatrix_Impl {
    fn GetEffectId(&self) -> Result<GUID> {
        Ok(COLOR_MATRIX_EFFECT)
    }

    fn GetNamedPropertyMapping(
        &self,
        _name: &PCWSTR,
        _index: *mut u32,
        _mapping: *mut GRAPHICS_EFFECT_PROPERTY_MAPPING,
    ) -> Result<()> {
        Err(E_NOTIMPL.into())
    }

    fn GetPropertyCount(&self) -> Result<u32> {
        Ok(3)
    }

    fn GetProperty(&self, index: u32) -> Result<IPropertyValue> {
        let clamp_output = true;
        match index {
            0 => PropertyValue::CreateSingleArray(&self.matrix)?.cast(),
            1 => PropertyValue::CreateUInt32(PREMULTIPLIED_ALPHA)?.cast(),
            2 => PropertyValue::CreateBoolean(clamp_output)?.cast(),
            _ => Err(E_BOUNDS.into()),
        }
    }

    fn GetSource(&self, _index: u32) -> Result<IGraphicsEffectSource> {
        Ok(self.source.clone())
    }

    fn GetSourceCount(&self) -> Result<u32> {
        Ok(1)
    }
}
