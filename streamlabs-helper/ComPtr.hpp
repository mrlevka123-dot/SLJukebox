#pragma once
#ifdef _WIN32

// Small COM smart pointer for SDK environments that do not ship WRL headers.
template <class T>
class SljComPtr {
public:
    SljComPtr() noexcept = default;
    SljComPtr(SljComPtr const&) = delete;
    SljComPtr& operator=(SljComPtr const&) = delete;

    SljComPtr(SljComPtr&& other) noexcept : m_ptr(other.Detach()) {}
    SljComPtr& operator=(SljComPtr&& other) noexcept {
        if (this != &other) Reset(other.Detach());
        return *this;
    }

    ~SljComPtr() { Reset(); }

    T* Get() const noexcept { return m_ptr; }
    T* operator->() const noexcept { return m_ptr; }
    explicit operator bool() const noexcept { return m_ptr != nullptr; }

    T** GetAddressOf() noexcept { return &m_ptr; }
    T** ReleaseAndGetAddressOf() noexcept {
        Reset();
        return &m_ptr;
    }

    // Supports COM APIs and IID_PPV_ARGS(&ptr) in the same way as WRL.
    T** operator&() noexcept { return ReleaseAndGetAddressOf(); }

    T* Detach() noexcept {
        T* value = m_ptr;
        m_ptr = nullptr;
        return value;
    }

    void Reset(T* replacement = nullptr) noexcept {
        T* old = m_ptr;
        m_ptr = replacement;
        if (old) old->Release();
    }

private:
    T* m_ptr = nullptr;
};

#endif
