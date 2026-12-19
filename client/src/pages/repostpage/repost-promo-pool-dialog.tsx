import {type ChangeEvent, useState} from "react";
import {Film, Loader2, Plus, RotateCcw, Trash2, Upload} from "lucide-react";
import {toast} from "sonner";
import {Badge} from "@/components/ui/badge";
import {Button} from "@/components/ui/button";
import {
    Dialog,
    DialogContent,
    DialogDescription,
    DialogHeader,
    DialogTitle,
} from "@/components/ui/dialog";
import {Input} from "@/components/ui/input";
import {Switch} from "@/components/ui/switch";
import {Textarea} from "@/components/ui/textarea";
import {
    useDeleteApiV1RepostPromoItemsId,
    usePostApiV1RepostSettingsSettingsIdPromoItems,
    usePutApiV1RepostPromoItemsId,
} from "@/api/endpoints/repost/repost.ts";
import {
    RepostPoolRepeatMode,
    type RepostPromoItemDto,
} from "@/api/endpoints/tgPosterAPI.schemas.ts";
import {REPOST_POOL_REPEAT_MODE_LABELS} from "@/pages/repostpage/repost-randomness-fields.tsx";

interface RepostPromoPoolDialogProps {
    settingsId: string;
    campaignName: string;
    poolRepeatMode?: RepostPoolRepeatMode;
    poolRepeatCooldownDays?: number;
    items: RepostPromoItemDto[];
    open: boolean;
    onOpenChange: (open: boolean) => void;
    onChanged: () => void;
}

function buildPromoFileUrl(fileId: string, accessToken?: string): string {
    const encoded = encodeURIComponent(accessToken ?? "");
    return `/api/v1/repost/promo-files/${fileId}?token=${encoded}`;
}

function PromoItemCard({
    item,
    poolRepeatMode,
    onChanged,
}: {
    item: RepostPromoItemDto;
    poolRepeatMode: RepostPoolRepeatMode;
    onChanged: () => void;
}) {
    const [isEditing, setIsEditing] = useState(false);
    const [draftCaptions, setDraftCaptions] = useState<string[]>(
        item.captionVariants.length > 0 ? item.captionVariants : [""],
    );

    const {mutate: updateItem, isPending: isUpdating} = usePutApiV1RepostPromoItemsId({
        mutation: {
            onSuccess: () => {
                toast.success("Креатив обновлён");
                setIsEditing(false);
                onChanged();
            },
            onError: (error) => {
                toast.error("Ошибка обновления", {
                    description: error.title || "Не удалось обновить креатив",
                });
            },
        },
    });

    const {mutate: deleteItem, isPending: isDeleting} = useDeleteApiV1RepostPromoItemsId({
        mutation: {
            onSuccess: () => {
                toast.success("Креатив удалён");
                onChanged();
            },
            onError: (error) => {
                toast.error("Ошибка удаления", {
                    description: error.title || "Не удалось удалить креатив",
                });
            },
        },
    });

    function handleToggleActive(checked: boolean) {
        updateItem({
            id: item.id,
            data: {
                isActive: checked,
                captionVariants: item.captionVariants,
                resetRepeatHistory: checked && item.isExhausted ? true : undefined,
            },
        });
    }

    function handleResetHistory() {
        updateItem({
            id: item.id,
            data: {
                isActive: true,
                captionVariants: item.captionVariants,
                resetRepeatHistory: true,
            },
        });
    }

    function handleSaveCaptions() {
        const cleaned = draftCaptions.map((c) => c.trim()).filter((c) => c.length > 0);
        updateItem({
            id: item.id,
            data: {
                isActive: item.isActive,
                captionVariants: cleaned,
            },
        });
    }

    const isBusy = isUpdating || isDeleting;
    const eligibleCount = item.eligibleDestinationsCount ?? 0;
    const sentDestinationsCount = item.sentDestinationsCount ?? 0;
    const isSentToAllChats =
        item.isActive
        && poolRepeatMode === RepostPoolRepeatMode.OncePerChat
        && eligibleCount > 0
        && sentDestinationsCount >= eligibleCount;

    return (
        <div className="rounded-lg border p-3 space-y-3">
            <div className="flex flex-wrap items-center justify-between gap-2">
                <div className="flex flex-wrap items-center gap-2">
                    <Badge
                        variant={item.isActive ? (isSentToAllChats ? "outline" : "default") : "secondary"}
                        className="text-xs"
                    >
                        {item.isActive
                            ? isSentToAllChats
                                ? `Во всех чатах (${sentDestinationsCount}/${eligibleCount})`
                                : "Активен"
                            : item.isExhausted
                                ? "Отработан"
                                : "Пауза"}
                    </Badge>
                    <Badge variant="outline" className="text-xs">
                        Файлов: {item.files.length}
                    </Badge>
                    <Badge variant="outline" className="text-xs">
                        Отправок: {item.sentCount}
                    </Badge>
                    {eligibleCount > 0 && (
                        <Badge variant="outline" className="text-xs">
                            Чатов: {sentDestinationsCount}/{eligibleCount}
                        </Badge>
                    )}
                </div>
                <div className="flex items-center gap-2">
                    <Switch
                        checked={item.isActive}
                        onCheckedChange={handleToggleActive}
                        disabled={isBusy}
                    />
                    {(item.isExhausted || item.sentCount > 0) && (
                        <Button
                            variant="outline"
                            size="sm"
                            onClick={handleResetHistory}
                            disabled={isBusy}
                            className="gap-1"
                        >
                            <RotateCcw className="h-3.5 w-3.5"/>
                            {item.isExhausted ? "Включить заново" : "Сбросить повторы"}
                        </Button>
                    )}
                    <Button
                        variant="outline"
                        size="sm"
                        onClick={() => {
                            setDraftCaptions(item.captionVariants.length > 0 ? [...item.captionVariants] : [""]);
                            setIsEditing((prev) => !prev);
                        }}
                        disabled={isBusy}
                    >
                        {isEditing ? "Скрыть" : "Подписи"}
                    </Button>
                    <Button
                        variant="ghost"
                        size="icon"
                        className="h-8 w-8 text-muted-foreground hover:text-destructive"
                        onClick={() => deleteItem({id: item.id})}
                        disabled={isBusy}
                        title="Удалить креатив"
                    >
                        {isDeleting ? <Loader2 className="h-4 w-4 animate-spin"/> : <Trash2 className="h-4 w-4"/>}
                    </Button>
                </div>
            </div>

            {item.files.length > 0 && (
                <div className="flex flex-wrap gap-2">
                    {item.files.map((file) => {
                        const url = buildPromoFileUrl(file.id, file.accessToken);
                        const isVideo = file.fileType === "Video" || file.contentType.startsWith("video/");
                        return isVideo ? (
                            <div
                                key={file.id}
                                className="relative h-24 w-24 rounded overflow-hidden border bg-muted flex items-center justify-center"
                                title={file.fileName}
                            >
                                <video
                                    src={url}
                                    preload="metadata"
                                    className="h-full w-full object-cover"
                                    muted
                                />
                                <span className="absolute bottom-1 right-1 rounded bg-black/70 px-1 py-0.5 text-[10px] text-white flex items-center gap-0.5">
                                    <Film className="h-2.5 w-2.5"/>
                                    Видео
                                </span>
                            </div>
                        ) : (
                            <img
                                key={file.id}
                                src={url}
                                alt={file.fileName}
                                className="h-24 w-24 rounded object-cover border bg-muted"
                            />
                        );
                    })}
                </div>
            )}

            {isEditing ? (
                <div className="space-y-2 border-t pt-2">
                    {draftCaptions.map((caption, index) => (
                        <div key={index} className="flex items-start gap-2">
                            <Textarea
                                rows={2}
                                value={caption}
                                onChange={(e) => {
                                    const next = [...draftCaptions];
                                    next[index] = e.target.value;
                                    setDraftCaptions(next);
                                }}
                                placeholder={`Вариант подписи #${index + 1} (поддерживается HTML Telegram)`}
                                disabled={isBusy}
                            />
                            <Button
                                type="button"
                                variant="ghost"
                                size="icon"
                                className="h-8 w-8 shrink-0 text-muted-foreground hover:text-destructive"
                                onClick={() => setDraftCaptions(draftCaptions.filter((_, i) => i !== index))}
                                disabled={isBusy}
                            >
                                <Trash2 className="h-4 w-4"/>
                            </Button>
                        </div>
                    ))}
                    <div className="flex items-center justify-between gap-2">
                        <Button
                            type="button"
                            variant="outline"
                            size="sm"
                            onClick={() => setDraftCaptions([...draftCaptions, ""])}
                            disabled={isBusy}
                        >
                            <Plus className="h-3.5 w-3.5 mr-1"/>
                            Добавить вариант
                        </Button>
                        <Button
                            type="button"
                            size="sm"
                            onClick={handleSaveCaptions}
                            disabled={isBusy}
                        >
                            {isUpdating && <Loader2 className="h-3.5 w-3.5 mr-1 animate-spin"/>}
                            Сохранить подписи
                        </Button>
                    </div>
                </div>
            ) : item.captionVariants.length > 0 ? (
                <div className="space-y-1 text-sm">
                    {item.captionVariants.map((caption, index) => (
                        <p key={index} className="rounded bg-muted/50 px-2 py-1 whitespace-pre-wrap break-words">
                            <span className="text-xs text-muted-foreground mr-1.5">#{index + 1}</span>
                            {caption}
                        </p>
                    ))}
                </div>
            ) : (
                <p className="text-xs text-muted-foreground">Без подписи (только медиа)</p>
            )}
        </div>
    );
}

export function RepostPromoPoolDialog({
    settingsId,
    campaignName,
    poolRepeatMode = RepostPoolRepeatMode.CycleLeastRecent,
    poolRepeatCooldownDays = 7,
    items,
    open,
    onOpenChange,
    onChanged,
}: RepostPromoPoolDialogProps) {
    const [selectedFiles, setSelectedFiles] = useState<File[]>([]);
    const [captionVariants, setCaptionVariants] = useState<string[]>([""]);
    const [fileInputKey, setFileInputKey] = useState(0);

    const {mutate: createPromoItem, isPending: isUploading} = usePostApiV1RepostSettingsSettingsIdPromoItems({
        mutation: {
            onSuccess: () => {
                toast.success("Креатив добавлен в пул медиа");
                setSelectedFiles([]);
                setCaptionVariants([""]);
                setFileInputKey((k) => k + 1);
                onChanged();
            },
            onError: (error) => {
                toast.error("Ошибка загрузки", {
                    description: error.title || "Не удалось добавить креатив",
                });
            },
        },
    });

    function handleFilesChange(e: ChangeEvent<HTMLInputElement>) {
        const files = Array.from(e.target.files ?? []);
        if (files.length > 10) {
            toast.error("Можно загрузить не более 10 файлов за раз");
            return;
        }
        setSelectedFiles(files);
    }

    function handleCreate() {
        const cleanedCaptions = captionVariants.map((c) => c.trim()).filter((c) => c.length > 0);
        if (selectedFiles.length === 0 && cleanedCaptions.length === 0) {
            toast.error("Добавьте хотя бы один файл или вариант текста");
            return;
        }

        createPromoItem({
            settingsId,
            data: {
                CaptionVariants: cleanedCaptions,
                Files: selectedFiles,
            },
        });
    }

    return (
        <Dialog open={open} onOpenChange={onOpenChange}>
            <DialogContent className="sm:max-w-[680px] max-h-[90vh] overflow-y-auto">
                <DialogHeader>
                    <DialogTitle>Пул медиа — {campaignName}</DialogTitle>
                    <DialogDescription>
                        Режим повторов:{" "}
                        <span className="font-medium text-foreground">
                            {poolRepeatMode === RepostPoolRepeatMode.CooldownDays
                                ? `не чаще 1 раза в ${poolRepeatCooldownDays} дн.`
                                : REPOST_POOL_REPEAT_MODE_LABELS[poolRepeatMode]}
                        </span>
                        . Отработанные креативы остаются в пуле и их можно включить заново вручную
                    </DialogDescription>
                </DialogHeader>

                <div className="rounded-lg border p-4 space-y-3 bg-muted/20">
                    <p className="text-sm font-medium">Добавить креатив</p>
                    <Input
                        key={fileInputKey}
                        type="file"
                        accept="image/*,video/*"
                        multiple
                        onChange={handleFilesChange}
                        disabled={isUploading}
                    />
                    {selectedFiles.length > 0 && (
                        <div className="flex flex-wrap gap-1.5">
                            {selectedFiles.map((file, idx) => (
                                <Badge key={`${file.name}-${idx}`} variant="secondary" className="text-xs">
                                    {file.name}
                                </Badge>
                            ))}
                        </div>
                    )}

                    <div className="space-y-2">
                        {captionVariants.map((caption, index) => (
                            <div key={index} className="flex items-start gap-2">
                                <Textarea
                                    rows={2}
                                    value={caption}
                                    onChange={(e) => {
                                        const next = [...captionVariants];
                                        next[index] = e.target.value;
                                        setCaptionVariants(next);
                                    }}
                                    placeholder={`Вариант подписи #${index + 1} (можно оставить пустым при загрузке медиа)`}
                                    disabled={isUploading}
                                />
                                {captionVariants.length > 1 && (
                                    <Button
                                        type="button"
                                        variant="ghost"
                                        size="icon"
                                        className="h-8 w-8 shrink-0 text-muted-foreground hover:text-destructive"
                                        onClick={() => setCaptionVariants(captionVariants.filter((_, i) => i !== index))}
                                        disabled={isUploading}
                                    >
                                        <Trash2 className="h-4 w-4"/>
                                    </Button>
                                )}
                            </div>
                        ))}
                    </div>

                    <div className="flex flex-wrap items-center justify-between gap-2">
                        <Button
                            type="button"
                            variant="outline"
                            size="sm"
                            onClick={() => setCaptionVariants([...captionVariants, ""])}
                            disabled={isUploading}
                        >
                            <Plus className="h-3.5 w-3.5 mr-1"/>
                            Ещё вариант подписи
                        </Button>
                        <Button
                            type="button"
                            size="sm"
                            onClick={handleCreate}
                            disabled={isUploading}
                            className="gap-1.5"
                        >
                            {isUploading ? (
                                <Loader2 className="h-3.5 w-3.5 animate-spin"/>
                            ) : (
                                <Upload className="h-3.5 w-3.5"/>
                            )}
                            Добавить в пул
                        </Button>
                    </div>
                </div>

                <div className="space-y-3 pt-2">
                    <div className="flex items-center justify-between">
                        <h4 className="text-sm font-semibold">Креативы в пуле ({items.length})</h4>
                    </div>

                    {items.length === 0 ? (
                        <p className="text-sm text-muted-foreground text-center py-6 border rounded">
                            В пуле пока нет креативов. Загрузите медиа или добавьте текстовый вариант выше
                        </p>
                    ) : (
                        <div className="space-y-3">
                            {items.map((item) => (
                                <PromoItemCard
                                    key={item.id}
                                    item={item}
                                    poolRepeatMode={poolRepeatMode}
                                    onChanged={onChanged}
                                />
                            ))}
                        </div>
                    )}
                </div>
            </DialogContent>
        </Dialog>
    );
}
