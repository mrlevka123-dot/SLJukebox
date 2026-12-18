#include <Geode/Geode.hpp>
#include <Geode/modify/PauseLayer.hpp>
#include "StreamlabsVolume.hpp"
#include <algorithm>

using namespace geode::prelude;
using namespace separate_song;

struct SliderCallback {
    CCObject* target = nullptr;
    SEL_MenuHandler selector = nullptr;
};

static SliderThumb* thumbOf(Slider* slider) {
    return slider->m_touchLogic ? slider->m_touchLogic->m_thumb : nullptr;
}

static SliderCallback retarget(Slider* slider, SliderCallback callback) {
    auto thumb = thumbOf(slider);
    SliderCallback previous{thumb->m_pListener, thumb->m_pfnSelector};
    thumb->setTarget(callback.target, callback.selector);
    return previous;
}

class $modify(StreamlabsJukeboxPauseVolume, PauseLayer) {
    struct Fields {
        bool streamlabs = false;
        // Retained, so the toggle never touches a freed node if another mod removes or replaces
        // these after setup. It then only changes the detached nodes.
        Ref<Slider> music;
        Ref<Slider> effects;
        Ref<CCSprite> musicIcon;
        Ref<CCSprite> effectsIcon;
        SliderCallback gameMusic;
        SliderCallback gameEffects;
        ButtonSprite* button = nullptr;
    };

    void customSetup() {
        PauseLayer::customSetup();
        auto fields = m_fields.self();
        // Node IDs (a required dependency) names these. If another mod removes or replaces them,
        // the checks below leave the pause menu alone.
        fields->music = typeinfo_cast<Slider*>(getChildByIDRecursive("music-slider"));
        fields->effects = typeinfo_cast<Slider*>(getChildByIDRecursive("sfx-slider"));
        fields->musicIcon = typeinfo_cast<CCSprite*>(getChildByIDRecursive("music-icon"));
        fields->effectsIcon = typeinfo_cast<CCSprite*>(getChildByIDRecursive("sfx-icon"));
        if (!fields->music || !fields->effects || fields->music == fields->effects) return;
        if (!thumbOf(fields->music) || !thumbOf(fields->effects)) return;
        auto play = getChildByIDRecursive("play-button");
        if (!play) return;

        // The toggle shares main-layer with the sliders, so GD 2.2091's hide-UI button hides it too.
        auto layer = fields->music->getParent();
        auto menu = CCMenu::create();
        menu->setID("streamlabs-volume-menu"_spr);
        menu->setPosition(ccp(0, 0));
        fields->button =
            ButtonSprite::create("Game", 54, true, "bigFont.fnt", "GJ_button_01.png", 22, .45f);
        auto button = CCMenuItemSpriteExtra::create(
            fields->button, this, menu_selector(StreamlabsJukeboxPauseVolume::onVolumeTarget)
        );
        button->setID("volume-target-toggle"_spr);

        auto playBox = play->boundingBox();
        float playBottom = layer
                               ->convertToNodeSpace(play->getParent()->convertToWorldSpace(
                                   ccp(playBox.getMinX(), playBox.getMinY())
                               ))
                               .y;
        auto thumbTopOf = [layer](Slider* slider) {
            auto thumb = thumbOf(slider);
            auto box = thumb->boundingBox();
            return layer
                ->convertToNodeSpace(
                    thumb->getParent()->convertToWorldSpace(ccp(box.getMinX(), box.getMaxY()))
                )
                .y;
        };
        float thumbTop = std::max(thumbTopOf(fields->music), thumbTopOf(fields->effects));
        float margin = 2.f;
        float shift = std::max(
            0.f, button->getScaledContentSize().height + 2.f * margin - (playBottom - thumbTop)
        );
        fields->music->setPositionY(fields->music->getPositionY() - shift);
        fields->effects->setPositionY(fields->effects->getPositionY() - shift);
        if (fields->musicIcon)
            fields->musicIcon->setPositionY(fields->musicIcon->getPositionY() - shift);
        if (fields->effectsIcon)
            fields->effectsIcon->setPositionY(fields->effectsIcon->getPositionY() - shift);

        button->setPosition(
            ccp((fields->music->getPositionX() + fields->effects->getPositionX()) / 2.f,
                (playBottom + thumbTop - shift) / 2.f)
        );
        menu->addChild(button);
        layer->addChild(menu, 10);
    }

    void onVolumeTarget(CCObject*) {
        auto fields = m_fields.self();
        fields->streamlabs = !fields->streamlabs;
        fields->button->setString(fields->streamlabs ? "Streamlabs" : "Game");
        auto color = fields->streamlabs ? ccc3(120, 210, 255) : ccc3(255, 255, 255);
        fields->button->setColor(color);
        if (fields->musicIcon) fields->musicIcon->setColor(color);
        if (fields->effectsIcon) fields->effectsIcon->setColor(color);
        auto audio = FMODAudioEngine::sharedEngine();
        fields->music->setValue(fields->streamlabs ? streamlabs_volume::music() : audio->getBackgroundMusicVolume());
        fields->effects->setValue(fields->streamlabs ? streamlabs_volume::effects() : audio->m_sfxVolume);
        fields->music->updateBar();
        fields->effects->updateBar();
        // Game callbacks are saved on each switch to Streamlabs, so another mod's callback is restored.
        // One set while in Streamlabs is dropped: it may forward to our handler and change the Streamlabs volume.
        if (fields->streamlabs) {
            fields->gameMusic =
                retarget(fields->music, {this, menu_selector(StreamlabsJukeboxPauseVolume::onStreamlabsMusic)});
            fields->gameEffects =
                retarget(fields->effects, {this, menu_selector(StreamlabsJukeboxPauseVolume::onStreamlabsEffects)});
        }
        else {
            retarget(fields->music, fields->gameMusic);
            retarget(fields->effects, fields->gameEffects);
        }
    }

    void onStreamlabsMusic(CCObject*) {
        streamlabs_volume::setMusic(m_fields->music->getValue());
    }

    void onStreamlabsEffects(CCObject*) {
        streamlabs_volume::setEffects(m_fields->effects->getValue());
    }
};
