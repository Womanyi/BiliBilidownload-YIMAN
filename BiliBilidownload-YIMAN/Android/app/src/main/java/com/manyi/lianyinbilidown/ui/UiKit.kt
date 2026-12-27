package com.manyi.lianyinbilidown.ui

import android.content.Context
import android.content.res.ColorStateList
import android.graphics.Color
import android.graphics.Typeface
import android.graphics.drawable.GradientDrawable
import android.view.Gravity
import android.view.View
import android.view.ViewGroup
import android.widget.ArrayAdapter
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.Spinner
import android.widget.TextView
import androidx.appcompat.widget.AppCompatTextView
import androidx.core.content.ContextCompat
import com.google.android.material.button.MaterialButton
import com.google.android.material.card.MaterialCardView
import com.google.android.material.imageview.ShapeableImageView
import com.google.android.material.shape.CornerFamily
import com.google.android.material.shape.ShapeAppearanceModel
import com.manyi.lianyinbilidown.R
import com.manyi.lianyinbilidown.data.AppCore

fun Context.dp(value: Number): Int = (value.toFloat() * resources.displayMetrics.density + 0.5f).toInt()
fun Context.color(id: Int): Int = ContextCompat.getColor(this, id)
fun Context.colorState(id: Int): ColorStateList = ColorStateList.valueOf(color(id))

fun Context.roundedBg(fill: Int, radius: Float, stroke: Int? = null, strokeWidth: Int = 1): GradientDrawable =
    GradientDrawable().apply {
        shape = GradientDrawable.RECTANGLE
        cornerRadius = dp(radius).toFloat()
        setColor(fill)
        if (stroke != null) setStroke(dp(strokeWidth), stroke)
    }

fun Context.gradientBg(radius: Float, start: Int, end: Int): GradientDrawable =
    GradientDrawable(GradientDrawable.Orientation.TL_BR, intArrayOf(start, end)).apply {
        cornerRadius = dp(radius).toFloat()
    }

fun Context.card(radius: Float = 20f, fill: Int = color(R.color.weilian_surface)): MaterialCardView =
    MaterialCardView(this).apply {
        this.radius = dp(radius).toFloat()
        cardElevation = 0f
        strokeWidth = dp(1)
        strokeColor = color(R.color.weilian_outline)
        setCardBackgroundColor(fill)
        isClickable = false
    }

fun Context.text(
    text: String,
    size: Float = 14f,
    colorId: Int = R.color.weilian_on_surface,
    bold: Boolean = false,
): TextView = AppCompatTextView(this).apply {
    this.text = text
    textSize = size
    setTextColor(color(colorId))
    if (bold) typeface = Typeface.create(Typeface.DEFAULT, Typeface.BOLD)
    includeFontPadding = false
}

fun Context.section(text: String): TextView = text(text, 18f, R.color.weilian_on_background, true).apply {
    letterSpacing = 0.01f
}

fun Context.caption(text: String): TextView = text(text, 12f, R.color.weilian_on_surface_variant).apply {
    setLineSpacing(dp(2).toFloat(), 1f)
}

// 便捷的 View 扩展：页面本身也是 View，可直接调用排版助手。
fun View.text(text: String, size: Float = 14f, colorId: Int = R.color.weilian_on_surface, bold: Boolean = false): TextView =
    context.text(text, size, colorId, bold)
fun View.section(text: String): TextView = context.section(text)
fun View.caption(text: String): TextView = context.caption(text)
fun View.body(text: String): TextView = context.body(text)
fun View.dp(value: Number): Int = context.dp(value)
fun View.color(id: Int): Int = context.color(id)

fun Context.body(text: String): TextView = text(text, 14f, R.color.weilian_on_surface_variant).apply {
    setLineSpacing(dp(3).toFloat(), 1f)
}

fun Context.primaryButton(text: String, icon: Int? = null): MaterialButton =
    MaterialButton(this).apply {
        this.text = text
        textSize = 14f
        isAllCaps = false
        cornerRadius = dp(14)
        backgroundTintList = colorState(R.color.weilian_primary)
        setTextColor(color(R.color.weilian_on_primary))
        insetTop = 0
        insetBottom = 0
        minHeight = dp(44)
        minimumHeight = dp(44)
        icon?.let {
            setIconResource(it)
            iconTint = colorState(R.color.weilian_on_primary)
            iconSize = dp(18)
            iconGravity = MaterialButton.ICON_GRAVITY_TEXT_START
            iconPadding = dp(6)
        }
        stateListAnimator = null
        WeilianMotion.pressBounce(this)
    }

fun Context.outlineButton(text: String, icon: Int? = null): MaterialButton =
    MaterialButton(this).apply {
        this.text = text
        textSize = 14f
        isAllCaps = false
        cornerRadius = dp(14)
        backgroundTintList = colorState(R.color.weilian_surface)
        strokeWidth = dp(1)
        strokeColor = colorState(R.color.weilian_outline_variant)
        setTextColor(color(R.color.weilian_on_surface))
        insetTop = 0
        insetBottom = 0
        minHeight = dp(42)
        minimumHeight = dp(42)
        icon?.let {
            setIconResource(it)
            iconTint = colorState(R.color.weilian_on_surface_variant)
            iconSize = dp(18)
            iconGravity = MaterialButton.ICON_GRAVITY_TEXT_START
            iconPadding = dp(6)
        }
        stateListAnimator = null
        WeilianMotion.pressBounce(this)
    }

fun Context.iconButton(icon: Int, tintId: Int = R.color.weilian_on_surface_variant): MaterialButton =
    MaterialButton(this, null, com.google.android.material.R.attr.materialIconButtonStyle).apply {
        setIconResource(icon)
        iconTint = colorState(tintId)
        iconSize = dp(22)
        iconGravity = MaterialButton.ICON_GRAVITY_START
        insetTop = 0
        insetBottom = 0
        cornerRadius = dp(12)
        backgroundTintList = colorState(R.color.weilian_surface_variant)
        minWidth = dp(40)
        minHeight = dp(40)
        stateListAnimator = null
        WeilianMotion.pressBounce(this)
    }

fun Context.tag(text: String, bg: Int = color(R.color.weilian_primary_container), fg: Int = color(R.color.weilian_on_primary_container)): TextView =
    this.text(text, 11f, R.color.weilian_on_surface).apply {
        setTextColor(fg)
        background = roundedBg(bg, 10f)
        setPadding(dp(9), dp(4), dp(9), dp(4))
    }

fun Context.coverView(width: Int = 128, height: Int = 72): ShapeableImageView =
    ShapeableImageView(this).apply {
        layoutParams = LinearLayout.LayoutParams(dp(width), dp(height))
        shapeAppearanceModel = ShapeAppearanceModel.builder().setAllCorners(CornerFamily.ROUNDED, dp(12).toFloat()).build()
        scaleType = ImageView.ScaleType.CENTER_CROP
        setBackgroundColor(color(R.color.weilian_surface_container_high))
        clipToOutline = true
    }

fun ImageView.load(url: String?) {
    if (!url.isNullOrBlank()) AppCore.images.load(url, this)
}

fun Context.labeledField(label: String, view: View): LinearLayout = LinearLayout(this).apply {
    orientation = LinearLayout.VERTICAL
    addView(caption(label).apply { setPadding(dp(2), 0, 0, dp(5)) })
    addView(view, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT))
}

fun View.labeledField(label: String, view: View): LinearLayout = context.labeledField(label, view)

fun Context.spinner(items: List<String>): Spinner = Spinner(this).apply {
    adapter = ArrayAdapter(this@spinner, android.R.layout.simple_spinner_dropdown_item, items)
    background = roundedBg(color(R.color.weilian_surface_variant), 12f, color(R.color.weilian_outline))
    setPadding(dp(10), 0, dp(10), 0)
    minimumHeight = dp(42)
}

fun LinearLayout.addWithMargin(view: View, marginTop: Int = 0, bottom: Int = 0, left: Int = 0, right: Int = 0) {
    val lp = LinearLayout.LayoutParams(
        if (view.layoutParams?.width == 0) ViewGroup.LayoutParams.WRAP_CONTENT else ViewGroup.LayoutParams.MATCH_PARENT,
        ViewGroup.LayoutParams.WRAP_CONTENT
    )
    lp.setMargins(context.dp(left), context.dp(marginTop), context.dp(right), context.dp(bottom))
    addView(view, lp)
}

fun LinearLayout.addRow(vararg views: View) {
    val row = LinearLayout(context).apply {
        orientation = LinearLayout.HORIZONTAL
        gravity = Gravity.CENTER_VERTICAL
    }
    views.forEach { v ->
        row.addView(v, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f).apply {
            if (v !== views.first()) marginStart = context.dp(8)
        })
    }
    addView(row, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT))
}

fun TextView.ellipsize(maxLines: Int = 1) {
    this.maxLines = maxLines
    ellipsize = android.text.TextUtils.TruncateAt.END
}

fun View.setMargins(top: Int = 0, bottom: Int = 0, left: Int = 0, right: Int = 0) {
    val lp = layoutParams ?: return
    if (lp is ViewGroup.MarginLayoutParams) {
        lp.setMargins(context.dp(left), context.dp(top), context.dp(right), context.dp(bottom))
        layoutParams = lp
    }
}

object WeilianMotion {
    fun enterUp(view: View, delay: Long = 0) {
        view.alpha = 0f
        view.translationY = view.context.dp(10).toFloat()
        view.animate().alpha(1f).translationY(0f).setStartDelay(delay).setDuration(250)
            .setInterpolator(android.view.animation.DecelerateInterpolator()).start()
    }

    fun pressBounce(view: View) {
        view.setOnTouchListener { v, event ->
            when (event.actionMasked) {
                android.view.MotionEvent.ACTION_DOWN -> v.animate().scaleX(0.96f).scaleY(0.96f).setDuration(70).start()
                android.view.MotionEvent.ACTION_UP, android.view.MotionEvent.ACTION_CANCEL ->
                    v.animate().scaleX(1f).scaleY(1f).setDuration(160)
                        .setInterpolator(android.view.animation.OvershootInterpolator(1.6f)).start()
            }
            false
        }
    }
}
